using Microsoft.EntityFrameworkCore;
using SampleMvcApp.Data;
using SampleMvcApp.Models;

namespace SampleMvcApp.Services;

/// <summary>
/// Periodically reconciles the on-disk authoritative zone set with PostgreSQL.
/// This ensures domain suspension, expiry, verification loss, or deletion can
/// withdraw a zone even when no DNS-record endpoint is called.
/// </summary>
public sealed class DnsZoneReconciliationService(
    IServiceScopeFactory scopeFactory,
    IDnsZonePublisher publisher,
    NameserverDelegationVerifier delegationVerifier,
    ILogger<DnsZoneReconciliationService> logger) : BackgroundService
{
    private static readonly TimeSpan ReconciliationInterval = TimeSpan.FromMinutes(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Reconcile once at startup, then repeat so lifecycle changes are reflected
        // even when no customer edits DNS records.
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ReconcileOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Scheduled DNS zone reconciliation failed.");
            }

            try
            {
                await Task.Delay(ReconciliationInterval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private async Task ReconcileOnceAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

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
        foreach (var domain in approvedDomains)
        {
            var domainRecords = records.Where(x => x.HostedDomainId == domain.Id).ToArray();
            var nameservers = delegationVerifier.GetExpectedNameservers(domain.Name);
            if (nameservers.Count == 0)
                throw new InvalidOperationException("Verified domain has no configured authoritative nameserver set.");

            zones.Add(domain.Name, DnsZoneFileRenderer.Render(domain.Name, domainRecords, nameservers));
        }

        var result = await publisher.ReconcileAsync(zones, cancellationToken);
        if (result.Status == "failed")
            logger.LogError("DNS reconciliation returned failed status. Approved zones: {ZoneCount}.", zones.Count);
        else
            logger.LogInformation(
                "DNS reconciliation completed. Published zones: {Published}; withdrawn zones: {Withdrawn}; status: {Status}.",
                result.PublishedZoneCount, result.WithdrawnZoneCount, result.Status);
    }
}
