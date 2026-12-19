using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using SampleMvcApp.Data;
using SampleMvcApp.Models;

namespace SampleMvcApp.Services;

public sealed class PortalService(AppDbContext db)
{
    public async Task<PortalDashboardViewModel> GetDashboardAsync(ClaimsPrincipal principal)
    {
        var account = await GetOrCreateAccountAsync(principal);
        var domains = await db.HostedDomains.Where(x => x.CustomerAccountId == account.Id)
            .Include(x => x.Mailboxes).OrderBy(x => x.Name).ToListAsync();
        return new PortalDashboardViewModel(account.DisplayName, account.Email, domains.Count,
            domains.Sum(x => x.Mailboxes.Count), domains);
    }
    public async Task<CustomerProfileInput> GetProfileAsync(ClaimsPrincipal principal)
    {
        var account = await GetOrCreateAccountAsync(principal);
        return new CustomerProfileInput { DisplayName = account.DisplayName, Email = account.Email, Phone = account.Phone, CompanyName = account.CompanyName };
    }
    public async Task UpdateProfileAsync(ClaimsPrincipal principal, CustomerProfileInput input)
    {
        var account = await GetOrCreateAccountAsync(principal);
        account.DisplayName = input.DisplayName.Trim(); account.Email = input.Email.Trim().ToLowerInvariant();
        account.Phone = input.Phone.Trim(); account.CompanyName = input.CompanyName.Trim();
        await db.SaveChangesAsync();
    }
    public async Task<List<HostedDomain>> GetDomainsAsync(ClaimsPrincipal principal)
    {
        var account = await GetOrCreateAccountAsync(principal);
        return await db.HostedDomains.Where(x => x.CustomerAccountId == account.Id).Include(x => x.Mailboxes).OrderBy(x => x.Name).ToListAsync();
    }
    public async Task AddDomainAsync(ClaimsPrincipal principal, string input)
    {
        var account = await GetOrCreateAccountAsync(principal);
        var domain = AddressValidator.NormalizeDomain(input);
        if (await db.HostedDomains.AnyAsync(x => x.Name == domain)) throw new InvalidOperationException("That domain is already registered.");
        db.HostedDomains.Add(new HostedDomain { CustomerAccountId = account.Id, Name = domain, Status = DomainStatus.PendingDns, DnsStatus = DnsVerificationStatus.NotChecked });
        await db.SaveChangesAsync();
    }
    public async Task<OwnershipChallengeInstructions> CreateDomainOwnershipChallengeAsync(ClaimsPrincipal principal, Guid domainId)
    {
        var domain = await GetOwnedDomainAsync(principal, domainId);
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        domain.OwnershipChallenge = token;
        domain.OwnershipChallengeExpiresAt = DateTimeOffset.UtcNow.AddHours(24);
        domain.OwnershipVerifiedAt = null;
        await db.SaveChangesAsync();
        return new OwnershipChallengeInstructions(DomainOwnershipVerifier.GetRecordName(domain.Name),
            DomainOwnershipVerifier.ValuePrefix + token, domain.OwnershipChallengeExpiresAt.Value);
    }
    public Task<HostedDomain> GetDomainForOwnershipVerificationAsync(ClaimsPrincipal principal, Guid domainId) => GetOwnedDomainAsync(principal, domainId);
    public async Task MarkDomainOwnershipVerifiedAsync(ClaimsPrincipal principal, Guid domainId, string expectedChallenge)
    {
        var domain = await GetOwnedDomainAsync(principal, domainId);
        if (string.IsNullOrWhiteSpace(domain.OwnershipChallenge) ||
            !string.Equals(domain.OwnershipChallenge, expectedChallenge, StringComparison.Ordinal) ||
            domain.OwnershipChallengeExpiresAt is null || domain.OwnershipChallengeExpiresAt <= DateTimeOffset.UtcNow)
            throw new InvalidOperationException("The ownership challenge has expired or changed. Generate a new TXT challenge.");
        domain.OwnershipVerifiedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
    }
    public async Task UpdateDomainDnsStatusAsync(ClaimsPrincipal principal, Guid domainId, DnsVerificationStatus status)
    {
        var domain = await GetOwnedDomainAsync(principal, domainId);
        // A-record matching is not proof of domain ownership.
        domain.DnsStatus = status;
        await db.SaveChangesAsync();
    }
    public async Task AddMailboxAsync(ClaimsPrincipal principal, Guid domainId, string input)
    {
        var localPart = AddressValidator.NormalizeMailboxLocalPart(input);
        var domain = await GetOwnedDomainAsync(principal, domainId);
        if (await db.Mailboxes.AnyAsync(x => x.HostedDomainId == domainId && x.LocalPart == localPart)) throw new InvalidOperationException("That mailbox already exists.");
        db.Mailboxes.Add(new Mailbox { HostedDomainId = domain.Id, LocalPart = localPart, QuotaBytes = 1_073_741_824, Status = MailboxStatus.PendingProvisioning });
        await db.SaveChangesAsync();
    }
    public async Task DeleteMailboxAsync(ClaimsPrincipal principal, Guid mailboxId)
    {
        var account = await GetOrCreateAccountAsync(principal);
        var mailbox = await db.Mailboxes.SingleOrDefaultAsync(x => x.Id == mailboxId && x.HostedDomain!.CustomerAccountId == account.Id);
        if (mailbox is null) throw new InvalidOperationException("The mailbox was not found in your account.");
        db.Mailboxes.Remove(mailbox); await db.SaveChangesAsync();
    }
    private async Task<HostedDomain> GetOwnedDomainAsync(ClaimsPrincipal principal, Guid domainId)
    {
        var account = await GetOrCreateAccountAsync(principal);
        return await db.HostedDomains.SingleOrDefaultAsync(x => x.Id == domainId && x.CustomerAccountId == account.Id)
            ?? throw new InvalidOperationException("The selected domain was not found in your account.");
    }
    private async Task<CustomerAccount> GetOrCreateAccountAsync(ClaimsPrincipal principal)
    {
        var subject = principal.FindFirst("sub")?.Value ?? principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrWhiteSpace(subject)) throw new InvalidOperationException("The signed-in identity does not contain a stable subject identifier.");
        var account = await db.CustomerAccounts.SingleOrDefaultAsync(x => x.AuthSubject == subject);
        if (account is not null) return account;
        account = new CustomerAccount { AuthSubject = subject, Email = principal.FindFirst("email")?.Value ?? "",
            DisplayName = principal.FindFirst("name")?.Value ?? principal.FindFirst("nickname")?.Value ?? principal.Identity?.Name ?? "Customer" };
        db.CustomerAccounts.Add(account);
        try { await db.SaveChangesAsync(); return account; }
        catch (DbUpdateException ex) when (IsAuthSubjectUniqueViolation(ex))
        {
            db.Entry(account).State = EntityState.Detached;
            var concurrentlyCreated = await db.CustomerAccounts.SingleOrDefaultAsync(x => x.AuthSubject == subject);
            if (concurrentlyCreated is not null) return concurrentlyCreated;
            throw;
        }
    }
    private static bool IsAuthSubjectUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_CustomerAccounts_AuthSubject" };
}
public sealed record OwnershipChallengeInstructions(string RecordName, string RecordValue, DateTimeOffset ExpiresAt);
public sealed record PortalDashboardViewModel(string DisplayName, string Email, int DomainCount, int MailboxCount, IReadOnlyList<HostedDomain> Domains);
