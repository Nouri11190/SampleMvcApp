using System.Globalization;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SampleMvcApp.Data;
using SampleMvcApp.Models;

namespace SampleMvcApp.Services;

public sealed class PortalService(AppDbContext db)
{
    public async Task<PortalDashboardViewModel> GetDashboardAsync(ClaimsPrincipal principal)
    {
        var account = await GetOrCreateAccountAsync(principal);
        var domains = await db.HostedDomains
            .Where(x => x.CustomerAccountId == account.Id)
            .Include(x => x.Mailboxes)
            .OrderBy(x => x.Name)
            .ToListAsync();

        return new PortalDashboardViewModel(
            account.DisplayName,
            account.Email,
            domains.Count,
            domains.Sum(x => x.Mailboxes.Count),
            domains);
    }

    public async Task<List<HostedDomain>> GetDomainsAsync(ClaimsPrincipal principal)
    {
        var account = await GetOrCreateAccountAsync(principal);
        return await db.HostedDomains.Where(x => x.CustomerAccountId == account.Id)
            .Include(x => x.Mailboxes).OrderBy(x => x.Name).ToListAsync();
    }

    public async Task AddDomainAsync(ClaimsPrincipal principal, string input)
    {
        var account = await GetOrCreateAccountAsync(principal);
        var domain = NormalizeDomain(input);
        if (await db.HostedDomains.AnyAsync(x => x.Name == domain))
            throw new InvalidOperationException("That domain is already registered.");

        db.HostedDomains.Add(new HostedDomain
        {
            CustomerAccountId = account.Id,
            Name = domain,
            Status = DomainStatus.PendingDns
        });
        await db.SaveChangesAsync();
    }

    public async Task AddMailboxAsync(ClaimsPrincipal principal, Guid domainId, string input)
    {
        var account = await GetOrCreateAccountAsync(principal);
        var localPart = (input ?? "").Trim().ToLowerInvariant();
        if (!Regex.IsMatch(localPart, @"^[a-z0-9][a-z0-9._+-]{0,63}$") ||
            localPart.EndsWith('.') || localPart.Contains("..", StringComparison.Ordinal))
            throw new InvalidOperationException("Use 1–64 characters: letters, numbers, dots, underscores, plus signs or hyphens. Dots cannot be repeated or appear at the end.");

        var domain = await db.HostedDomains.SingleOrDefaultAsync(x =>
            x.Id == domainId && x.CustomerAccountId == account.Id);
        if (domain is null) throw new InvalidOperationException("The selected domain was not found in your account.");

        if (await db.Mailboxes.AnyAsync(x => x.HostedDomainId == domainId && x.LocalPart == localPart))
            throw new InvalidOperationException("That mailbox already exists.");

        db.Mailboxes.Add(new Mailbox
        {
            HostedDomainId = domainId,
            LocalPart = localPart,
            QuotaBytes = 1_073_741_824,
            Status = MailboxStatus.PendingProvisioning
        });
        await db.SaveChangesAsync();
    }

    private async Task<CustomerAccount> GetOrCreateAccountAsync(ClaimsPrincipal principal)
    {
        var subject = principal.FindFirst("sub")?.Value
            ?? principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(subject))
            throw new InvalidOperationException("The signed-in identity does not contain a stable subject identifier.");

        var account = await db.CustomerAccounts.SingleOrDefaultAsync(x => x.AuthSubject == subject);
        if (account is not null) return account;

        account = new CustomerAccount
        {
            AuthSubject = subject,
            Email = principal.FindFirst("email")?.Value ?? "",
            DisplayName = principal.FindFirst("name")?.Value
                ?? principal.FindFirst("nickname")?.Value
                ?? principal.Identity?.Name
                ?? "Customer"
        };
        db.CustomerAccounts.Add(account);
        await db.SaveChangesAsync();
        return account;
    }

    private static string NormalizeDomain(string input)
    {
        var value = (input ?? "").Trim().TrimEnd('.');
        try { value = new IdnMapping().GetAscii(value).ToLowerInvariant(); }
        catch (ArgumentException) { throw new InvalidOperationException("Enter a valid international or standard domain name."); }

        var labels = value.Split('.');
        if (value.Length > 253 || labels.Length < 2 ||
            Uri.CheckHostName(value) != UriHostNameType.Dns ||
            labels.Any(label => !Regex.IsMatch(label, @"^(?!-)[a-z0-9-]{1,63}(?<!-)$")))
            throw new InvalidOperationException("Enter a valid domain name, such as example.com. Each label must use letters, numbers or hyphens, and cannot start or end with a hyphen.");

        return value;
    }
}

public sealed record PortalDashboardViewModel(
    string DisplayName,
    string Email,
    int DomainCount,
    int MailboxCount,
    IReadOnlyList<HostedDomain> Domains);