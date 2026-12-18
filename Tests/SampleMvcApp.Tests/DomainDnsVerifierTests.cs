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
                ["RENDER_APEX_IPV4"] = "127.0.0.1"
            })
            .Build();
        var verifier = new DomainDnsVerifier(configuration);

        var result = await verifier.VerifyAsync("localhost");

        Assert.True(result.IsVerified);
        Assert.Contains("127.0.0.1", result.ResolvedIpv4Addresses);
        Assert.Equal("127.0.0.1", result.ExpectedIpv4Address);
    }

    [Fact]
    public void Constructor_UsesRenderDefaultWhenConfiguredAddressIsInvalid()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RENDER_APEX_IPV4"] = "not-an-ip-address"
            })
            .Build();
        var verifier = new DomainDnsVerifier(configuration);

        Assert.Equal(DomainDnsVerifier.DefaultRenderIpv4, verifier.ExpectedAddress);
    }
}
