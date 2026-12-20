using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using SampleMvcApp.Data;
using SampleMvcApp.Models;

namespace SampleMvcApp.Services;

public sealed class PortalService(AppDbContext db, StalwartProvisioningClient? stalwart = null)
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
    public async Task<StalwartProvisioningResult> ProvisionDomainAsync(ClaimsPrincipal principal, Guid domainId, CancellationToken cancellationToken = default)
    {
        if (stalwart?.IsEnabled != true) throw new InvalidOperationException("Stalwart provisioning is disabled until a real mail server is configured.");
        var domain = await GetOwnedDomainAsync(principal, domainId);
        if (string.Equals(domain.Name, "example.com", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("example.com is reserved for documentation and cannot be provisioned.");
        if (!domain.OwnershipVerifiedAt.HasValue)
            throw new InvalidOperationException("Verify domain ownership with the TXT challenge before provisioning.");
        if (!string.IsNullOrWhiteSpace(domain.StalwartDomainId))
        {
            domain.Status = DomainStatus.Active;
            await db.SaveChangesAsync();
            return StalwartProvisioningResult.Success("This domain is already registered on Stalwart and is marked active. DNS publication still requires verified DNS and parent delegation.", domain.StalwartDomainId);
        }

        domain.Status = DomainStatus.Provisioning;
        domain.ProvisioningError = null;
        await db.SaveChangesAsync();

        var result = await stalwart!.CreateDomainAsync(domain.Name, cancellationToken);
        if (result.Succeeded && !string.IsNullOrWhiteSpace(result.RemoteId))
        {
            domain.StalwartDomainId = result.RemoteId;
            domain.Status = DomainStatus.Active;
            domain.ProvisioningError = null;
        }
        else
        {
            domain.Status = DomainStatus.Failed;
            domain.ProvisioningError = SafeError(result.Message);
        }
        await db.SaveChangesAsync();
        return result;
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
        domain.DnsStatus = status;
        await db.SaveChangesAsync();
    }
    public async Task<Mailbox> AddMailboxAsync(ClaimsPrincipal principal, Guid domainId, string input)
    {
        var localPart = AddressValidator.NormalizeMailboxLocalPart(input);
        var domain = await GetOwnedDomainAsync(principal, domainId);
        if (await db.Mailboxes.AnyAsync(x => x.HostedDomainId == domainId && x.LocalPart == localPart))
            throw new InvalidOperationException("That mailbox already exists.");
        var mailbox = new Mailbox { HostedDomainId = domain.Id, LocalPart = localPart, QuotaBytes = 1_073_741_824, Status = MailboxStatus.PendingProvisioning };
        db.Mailboxes.Add(mailbox);
        await db.SaveChangesAsync();
        return mailbox;
    }
    public async Task<StalwartProvisioningResult> ProvisionMailboxAsync(ClaimsPrincipal principal, Guid mailboxId, string password, CancellationToken cancellationToken = default)
    {
        if (stalwart?.IsEnabled != true) throw new InvalidOperationException("Stalwart provisioning is disabled until a real mail server is configured.");
        var account = await GetOrCreateAccountAsync(principal);
        var mailbox = await db.Mailboxes.Include(x => x.HostedDomain)
            .SingleOrDefaultAsync(x => x.Id == mailboxId && x.HostedDomain!.CustomerAccountId == account.Id)
            ?? throw new InvalidOperationException("The mailbox was not found in your account.");
        var domain = mailbox.HostedDomain!;
        if (!domain.OwnershipVerifiedAt.HasValue || string.IsNullOrWhiteSpace(domain.StalwartDomainId))
            throw new InvalidOperationException("Verify ownership and provision the domain before creating its mailbox.");
        if (!string.IsNullOrWhiteSpace(mailbox.StalwartAccountId))
            return StalwartProvisioningResult.Success("This mailbox is already provisioned.", mailbox.StalwartAccountId);

        mailbox.Status = MailboxStatus.PendingProvisioning;
        mailbox.ProvisioningError = null;
        await db.SaveChangesAsync();

        var result = await stalwart!.CreateMailboxAsync(domain.StalwartDomainId, mailbox.LocalPart, password, mailbox.QuotaBytes, mailbox.Id.ToString("N"), cancellationToken);
        if (result.Succeeded && !string.IsNullOrWhiteSpace(result.RemoteId))
        {
            mailbox.StalwartAccountId = result.RemoteId;
            mailbox.Status = MailboxStatus.Active;
            mailbox.ProvisioningError = null;
        }
        else
        {
            mailbox.Status = MailboxStatus.Failed;
            mailbox.ProvisioningError = SafeError(result.Message);
        }
        await db.SaveChangesAsync();
        return result;
    }
    public async Task DeleteMailboxAsync(ClaimsPrincipal principal, Guid mailboxId, CancellationToken cancellationToken = default)
    {
        var account = await GetOrCreateAccountAsync(principal);
        var mailbox = await db.Mailboxes.SingleOrDefaultAsync(x => x.Id == mailboxId && x.HostedDomain!.CustomerAccountId == account.Id);
        if (mailbox is null) throw new InvalidOperationException("The mailbox was not found in your account.");
        if (!string.IsNullOrWhiteSpace(mailbox.StalwartAccountId))
        {
            if (stalwart?.IsEnabled != true)
                throw new InvalidOperationException("Stalwart provisioning is disabled. The local record was kept to avoid leaving an orphaned remote mailbox.");
            var result = await stalwart.DeleteMailboxAsync(mailbox.StalwartAccountId, cancellationToken);
            if (!result.Succeeded)
                throw new InvalidOperationException("The remote mailbox was not deleted, so the application record was kept. " + SafeError(result.Message));
        }
        db.Mailboxes.Remove(mailbox);
        await db.SaveChangesAsync();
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
    private static string SafeError(string message) => message.Length <= 500 ? message : message[..500];
    private static bool IsAuthSubjectUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_CustomerAccounts_AuthSubject" };
}
public sealed record OwnershipChallengeInstructions(string RecordName, string RecordValue, DateTimeOffset ExpiresAt);
public sealed record PortalDashboardViewModel(string DisplayName, string Email, int DomainCount, int MailboxCount, IReadOnlyList<HostedDomain> Domains);
