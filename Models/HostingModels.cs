namespace SampleMvcApp.Models;

public sealed class CustomerAccount
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string AuthSubject { get; set; } = "";
    public string Email { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Phone { get; set; } = "";
    public string CompanyName { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public ICollection<HostedDomain> Domains { get; set; } = new List<HostedDomain>();
}

public sealed class HostedDomain
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CustomerAccountId { get; set; }
    public CustomerAccount? CustomerAccount { get; set; }
    public string Name { get; set; } = "";
    public DomainStatus Status { get; set; } = DomainStatus.PendingDns;
    public DnsVerificationStatus DnsStatus { get; set; } = DnsVerificationStatus.NotChecked;
    public string? OwnershipChallenge { get; set; }
    public DateTimeOffset? OwnershipChallengeExpiresAt { get; set; }
    public DateTimeOffset? OwnershipVerifiedAt { get; set; }
    // Set only after an external DNS query confirms parent-zone NS delegation to our nameservers.
    public DateTimeOffset? NameserverDelegationVerifiedAt { get; set; }
    public string? StalwartDomainId { get; set; }
    public string? ProvisioningError { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public ICollection<Mailbox> Mailboxes { get; set; } = new List<Mailbox>();
}

public sealed class Mailbox
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid HostedDomainId { get; set; }
    public HostedDomain? HostedDomain { get; set; }
    public string LocalPart { get; set; } = "";
    public long QuotaBytes { get; set; } = 1_073_741_824;
    public long UsedBytes { get; set; }
    public MailboxStatus Status { get; set; } = MailboxStatus.PendingProvisioning;
    public string? StalwartAccountId { get; set; }
    public string? ProvisioningError { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public enum DomainStatus { PendingDns, Verified, Provisioning, Active, Suspended, Failed, Expired }
public enum DnsVerificationStatus { NotChecked, Pending, Verified, Failed }
public enum MailboxStatus { PendingProvisioning, Active, Suspended, Failed }
