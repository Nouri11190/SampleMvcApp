namespace SampleMvcApp.Models;

public sealed class DomainDnsRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid HostedDomainId { get; set; }
    public HostedDomain? HostedDomain { get; set; }
    public string Name { get; set; } = "@";
    public string Type { get; set; } = "A";
    public string Value { get; set; } = "";
    public int TtlSeconds { get; set; } = 3600;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
