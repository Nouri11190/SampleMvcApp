using System.Net;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SampleMvcApp.Data;
using SampleMvcApp.Models;

namespace SampleMvcApp.Controllers;

[ApiController]
[Authorize]
[Route("api/dns/zones/{domainId:guid}/records")]
public sealed class DnsRecordsController(AppDbContext db, SampleMvcApp.Services.IDnsZonePublisher publisher, SampleMvcApp.Services.NameserverDelegationVerifier delegationVerifier, ILogger<DnsRecordsController> logger) : ControllerBase
{
    private static readonly HashSet<string> SupportedTypes =
        new(StringComparer.Ordinal) { "A", "AAAA", "CNAME", "MX", "TXT", "NS", "CAA" };

    [HttpGet]
    public async Task<IActionResult> List(Guid domainId, CancellationToken cancellationToken)
    {
        var domain = await GetOwnedDomainAsync(domainId, cancellationToken);
        if (domain is null) return NotFound(new { error = "Domain not found." });

        var records = await db.DomainDnsRecords.AsNoTracking()
            .Where(x => x.HostedDomainId == domainId)
            .OrderBy(x => x.Name).ThenBy(x => x.Type)
            .Select(x => new DnsRecordResponse(x.Id, x.Name, x.Type, x.Value, x.TtlSeconds, x.CreatedAt))
            .ToListAsync(cancellationToken);

        return Ok(new DnsZoneResponse(domain.Name, records));
    }

    [HttpGet("zone-file")]
    public async Task<IActionResult> ExportZoneFile(Guid domainId, CancellationToken cancellationToken)
    {
        var domain = await GetOwnedDomainAsync(domainId, cancellationToken);
        if (domain is null) return NotFound(new { error = "Domain not found." });

        var records = await db.DomainDnsRecords.AsNoTracking()
            .Where(x => x.HostedDomainId == domainId)
            .OrderBy(x => x.Name).ThenBy(x => x.Type)
            .ToListAsync(cancellationToken);

        var nameservers = delegationVerifier.GetExpectedNameservers(domain.Name);
        if (nameservers.Count == 0)
            return Conflict(new { error = "Authoritative nameservers are not configured for this domain." });

        var zoneFile = SampleMvcApp.Services.DnsZoneFileRenderer.Render(domain.Name, records, nameservers);
        return File(System.Text.Encoding.UTF8.GetBytes(zoneFile), "text/dns", $"{domain.Name}.zone");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Guid domainId, [FromBody] CreateDnsRecordRequest input, CancellationToken cancellationToken)
    {
        var domain = await GetOwnedDomainAsync(domainId, cancellationToken);
        if (domain is null) return NotFound(new { error = "Domain not found." });

        var name = (input.Name ?? "@").Trim().ToLowerInvariant();
        var type = (input.Type ?? "").Trim().ToUpperInvariant();
        var value = (input.Value ?? "").Trim();

        if (!IsValidRecordName(name))
            return BadRequest(new { error = "Record name must be @ or a valid relative DNS name such as www or mail." });
        if (!SupportedTypes.Contains(type))
            return BadRequest(new { error = "Supported record types are A, AAAA, CNAME, MX, TXT, NS and CAA." });
        if (value.Length is 0 or > 2048 || value.Any(char.IsControl))
            return BadRequest(new { error = "Record value is required, must be at most 2048 characters, and cannot contain control characters." });
        if (input.TtlSeconds is < 60 or > 86400)
            return BadRequest(new { error = "TTL must be between 60 and 86400 seconds." });
        if (!IsValidValue(type, value))
            return BadRequest(new { error = $"The value is not valid for a {type} record." });

        var sameName = await db.DomainDnsRecords
            .Where(x => x.HostedDomainId == domainId && x.Name == name)
            .ToListAsync(cancellationToken);
        if (sameName.Any(x => x.Type == type))
            return Conflict(new { error = "A record of this type already exists at that name." });
        if (type == "CNAME" && sameName.Count != 0 || sameName.Any(x => x.Type == "CNAME"))
            return Conflict(new { error = "A CNAME cannot coexist with other record types at the same name." });

        var record = new DomainDnsRecord
        {
            HostedDomainId = domainId,
            Name = name,
            Type = type,
            Value = value,
            TtlSeconds = input.TtlSeconds
        };
        db.DomainDnsRecords.Add(record);
        await db.SaveChangesAsync(cancellationToken);

        var publication = await PublishCurrentZoneAsync(domain, domainId, cancellationToken);
        return CreatedAtAction(nameof(List), new { domainId },
            new { record = new DnsRecordResponse(record.Id, record.Name, record.Type, record.Value, record.TtlSeconds, record.CreatedAt), publication });
    }

    [HttpDelete("{recordId:guid}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid domainId, Guid recordId, CancellationToken cancellationToken)
    {
        var domain = await GetOwnedDomainAsync(domainId, cancellationToken);
        if (domain is null) return NotFound(new { error = "Domain not found." });

        var record = await db.DomainDnsRecords.SingleOrDefaultAsync(
            x => x.Id == recordId && x.HostedDomainId == domainId, cancellationToken);
        if (record is null) return NotFound(new { error = "DNS record not found." });

        db.DomainDnsRecords.Remove(record);
        await db.SaveChangesAsync(cancellationToken);
        var publication = await PublishCurrentZoneAsync(domain, domainId, cancellationToken);
        return Ok(new { deleted = true, publication });
    }


    private async Task<SampleMvcApp.Services.DnsZonePublishResult> PublishCurrentZoneAsync(
        HostedDomain changedDomain, Guid domainId, CancellationToken cancellationToken)
    {
        // Rebuild the complete approved set from PostgreSQL on every change.
        // Require ownership, explicit parent-zone nameserver delegation verification,
        // Active lifecycle state, and the separate application DNS check.
        var approvedDomains = await db.HostedDomains.AsNoTracking()
            .Where(x => x.OwnershipVerifiedAt != null &&
                        x.NameserverDelegationVerifiedAt != null &&
                        x.Status == DomainStatus.Active &&
                        x.DnsStatus == DnsVerificationStatus.Verified)
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);

        var approvedIds = approvedDomains.Select(x => x.Id).ToArray();
        var records = await db.DomainDnsRecords.AsNoTracking()
            .Where(x => approvedIds.Contains(x.HostedDomainId))
            .OrderBy(x => x.Name).ThenBy(x => x.Type)
            .ToListAsync(cancellationToken);

        var zones = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var approvedDomain in approvedDomains)
        {
            var domainRecords = records.Where(x => x.HostedDomainId == approvedDomain.Id).ToArray();
            var nameservers = delegationVerifier.GetExpectedNameservers(approvedDomain.Name);
            if (nameservers.Count == 0)
                throw new InvalidOperationException("Verified domain has no configured authoritative nameserver set.");

            zones.Add(approvedDomain.Name,
                SampleMvcApp.Services.DnsZoneFileRenderer.Render(approvedDomain.Name, domainRecords, nameservers));
        }

        try
        {
            return await publisher.ReconcileAsync(zones, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            logger.LogError(ex,
                "DNS publication reconciliation after a record change for {Domain} failed.", changedDomain.Name);
            return new SampleMvcApp.Services.DnsZonePublishResult("failed");
        }
    }

    private async Task<HostedDomain?> GetOwnedDomainAsync(Guid domainId, CancellationToken cancellationToken)
    {
        var subject = User.FindFirst("sub")?.Value ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(subject)) return null;

        return await db.HostedDomains
            .Include(x => x.CustomerAccount)
            .SingleOrDefaultAsync(x => x.Id == domainId && x.CustomerAccount!.AuthSubject == subject, cancellationToken);
    }

    private static bool IsValidRecordName(string name)
    {
        if (name == "@") return true;
        if (name.Length > 253 || name.StartsWith('.') || name.EndsWith('.') || name.Contains("..")) return false;
        return name.Split('.').All(label =>
            label.Length is >= 1 and <= 63 &&
            Regex.IsMatch(label, @"^(?!-)[a-z0-9-]+(?<!-)$", RegexOptions.CultureInvariant));
    }

    private static bool IsValidValue(string type, string value)
    {
        switch (type)
        {
            case "A":
                return IPAddress.TryParse(value, out var ipv4) && ipv4.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork;
            case "AAAA":
                return IPAddress.TryParse(value, out var ipv6) && ipv6.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6;
            case "CNAME":
            case "NS":
                return IsValidAbsoluteTarget(value);
            case "MX":
                var parts = value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                return parts.Length == 2 && ushort.TryParse(parts[0], out _) && IsValidAbsoluteTarget(parts[1]);
            case "TXT":
                return true;
            case "CAA":
                var caa = value.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
                return caa.Length == 3 && byte.TryParse(caa[0], out _) &&
                    Regex.IsMatch(caa[1], @"^[a-zA-Z0-9-]+$") && caa[2].Length >= 2 &&
                    caa[2].StartsWith('"') && caa[2].EndsWith('"');
            default:
                return false;
        }
    }

    private static bool IsValidAbsoluteTarget(string value)
    {
        var target = value.TrimEnd('.');
        if (target.Length is 0 or > 253 || target.Contains("..")) return false;
        return target.Split('.').All(label =>
            label.Length is >= 1 and <= 63 &&
            Regex.IsMatch(label, @"^(?!-)[a-zA-Z0-9-]+(?<!-)$", RegexOptions.CultureInvariant));
    }
}

public sealed record CreateDnsRecordRequest(string? Name, string? Type, string? Value, int TtlSeconds = 3600);
public sealed record DnsRecordResponse(Guid Id, string Name, string Type, string Value, int TtlSeconds, DateTimeOffset CreatedAt);
public sealed record DnsZoneResponse(string Domain, IReadOnlyList<DnsRecordResponse> Records);
