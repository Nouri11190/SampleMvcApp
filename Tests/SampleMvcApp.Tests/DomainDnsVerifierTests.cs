using Microsoft.Extensions.Configuration;
using SampleMvcApp.Services;
using Xunit;

namespace SampleMvcApp.Tests;

public sealed class DomainDnsVerifierTests
{
    [Fact]
    public async Task VerifyAsync_MatchesConfiguredIpv4Address()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["EXPECTED_DOMAIN_IPV4"] = "127.0.0.1"
            })
            .Build();
        var verifier = new DomainDnsVerifier(configuration);

        var result = await verifier.VerifyAsync("localhost");

        Assert.True(result.IsVerified);
        Assert.Contains("127.0.0.1", result.ResolvedIpv4Addresses);
        Assert.Equal("127.0.0.1", result.ExpectedIpv4Address);
    }

    [Fact]
    public async Task VerifyAsync_FailsClosedWhenExpectedAddressIsNotConfigured()
    {
        var configuration = new ConfigurationBuilder().Build();
        var verifier = new DomainDnsVerifier(configuration);

        var result = await verifier.VerifyAsync("localhost");

        Assert.False(result.IsVerified);
        Assert.Equal("not configured", result.ExpectedIpv4Address);
    }

    [Fact]
    public void Constructor_RejectsInvalidOrIpv6ExpectedAddress()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["EXPECTED_DOMAIN_IPV4"] = "::1"
            })
            .Build();
        var verifier = new DomainDnsVerifier(configuration);

        Assert.Equal("not configured", verifier.ExpectedAddress);
    }
}
