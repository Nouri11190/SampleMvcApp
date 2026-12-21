using Microsoft.Extensions.Configuration;
using SampleMvcApp.Services;
using Xunit;

namespace SampleMvcApp.Tests;

public sealed class NameserverDelegationVerifierTests
{
    [Fact]
    public async Task VerifyAsync_AcceptsExactParentDelegation()
    {
        var lookup = new StubLookup(new HashSet<string>(StringComparer.Ordinal)
        { "ns1.example.net", "ns2.example.net" });
        var verifier = Create(lookup);

        Assert.True(await verifier.VerifyAsync("Example.COM."));
        Assert.Equal("example.com", lookup.Domain);
        Assert.Equal(2, lookup.ParentServers.Count);
    }

    [Fact]
    public async Task VerifyAsync_RejectsMissingNameserver()
    {
        var verifier = Create(new StubLookup(new HashSet<string>(StringComparer.Ordinal)
        { "ns1.example.net" }));

        Assert.False(await verifier.VerifyAsync("example.com"));
    }

    [Fact]
    public async Task VerifyAsync_RejectsUnexpectedNameserver()
    {
        var verifier = Create(new StubLookup(new HashSet<string>(StringComparer.Ordinal)
        { "ns1.example.net", "ns3.example.net" }));

        Assert.False(await verifier.VerifyAsync("example.com"));
    }

    [Fact]
    public async Task VerifyAsync_FailsClosedWhenParentServersAreNotConfigured()
    {
        var lookup = new StubLookup(new HashSet<string>(StringComparer.Ordinal)
        { "ns1.example.net", "ns2.example.net" });
        var verifier = new NameserverDelegationVerifier(
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AUTHORITATIVE_NAMESERVERS"] = "ns1.example.net,ns2.example.net"
            }).Build(), lookup);

        Assert.False(await verifier.VerifyAsync("example.com"));
        Assert.Empty(lookup.ParentServers);
    }

    [Fact]
    public async Task VerifyAsync_FailsClosedWhenParentLookupFails()
    {
        var verifier = Create(new StubLookup(null));
        Assert.False(await verifier.VerifyAsync("example.com"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("bad..example")]
    [InlineData("-bad.example")]
    [InlineData("example.com;evil.net")]
    public async Task VerifyAsync_RejectsInvalidDomain(string domain)
    {
        var lookup = new StubLookup(new HashSet<string>());
        Assert.False(await Create(lookup).VerifyAsync(domain));
        Assert.Empty(lookup.ParentServers);
    }


    [Fact]
    public async Task VerifyAsync_UsesExactDomainProfile()
    {
        var lookup = new StubLookup(new HashSet<string>(StringComparer.Ordinal) { "ns3.example.org", "ns4.example.org" });
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["DNS_DELEGATION_PROFILES_JSON"] = """{"alpha.example.com":{"parentServerIps":["192.0.2.1"],"expectedNameservers":["ns1.example.net","ns2.example.net"]},"beta.example.org":{"parentServerIps":["198.51.100.10","198.51.100.11"],"expectedNameservers":["ns3.example.org","ns4.example.org"]}}"""
        }).Build();
        var verifier = new NameserverDelegationVerifier(configuration, lookup);

        Assert.True(await verifier.VerifyAsync("BETA.EXAMPLE.ORG."));
        Assert.Equal("beta.example.org", lookup.Domain);
        Assert.Equal(2, lookup.ParentServers.Count);
        Assert.Contains(System.Net.IPAddress.Parse("198.51.100.10"), lookup.ParentServers);
    }

    [Fact]
    public async Task VerifyAsync_FailsClosedWhenProfileHasOnlyOneNameserver()
    {
        var lookup = new StubLookup(new HashSet<string>(StringComparer.Ordinal) { "ns1.example.net" });
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["DNS_DELEGATION_PROFILES_JSON"] = """{"example.com":{"parentServerIps":["192.0.2.1"],"expectedNameservers":["ns1.example.net"]}}"""
        }).Build();
        var verifier = new NameserverDelegationVerifier(configuration, lookup);

        Assert.False(await verifier.VerifyAsync("example.com"));
        Assert.Empty(lookup.ParentServers);
        Assert.Empty(verifier.GetExpectedNameservers("example.com"));
    }

    [Fact]
    public async Task VerifyAsync_FailsClosedWhenExactDomainProfileIsMissing()
    {
        var lookup = new StubLookup(new HashSet<string>(StringComparer.Ordinal) { "ns1.example.net" });
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["DNS_DELEGATION_PROFILES_JSON"] = """{"other.example.com":{"parentServerIps":["192.0.2.1"],"expectedNameservers":["ns1.example.net"]}}"""
        }).Build();
        var verifier = new NameserverDelegationVerifier(configuration, lookup);

        Assert.False(await verifier.VerifyAsync("example.com"));
        Assert.Empty(lookup.ParentServers);
    }

    private static NameserverDelegationVerifier Create(StubLookup lookup)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["DNS_DELEGATION_PARENT_SERVER_IPS"] = "192.0.2.1,192.0.2.2",
            ["AUTHORITATIVE_NAMESERVERS"] = "NS1.EXAMPLE.NET., ns2.example.net"
        }).Build();
        return new NameserverDelegationVerifier(configuration, lookup);
    }

    private sealed class StubLookup(IReadOnlySet<string>? result) : IDnsParentDelegationLookup
    {
        public string Domain { get; private set; } = "";
        public IReadOnlyList<System.Net.IPAddress> ParentServers { get; private set; } = Array.Empty<System.Net.IPAddress>();

        public Task<IReadOnlySet<string>?> QueryNameserversAsync(
            string domain, IReadOnlyList<System.Net.IPAddress> parentServers, CancellationToken cancellationToken)
        {
            Domain = domain;
            ParentServers = parentServers;
            return Task.FromResult(result);
        }
    }
}
