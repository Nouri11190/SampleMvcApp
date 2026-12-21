using SampleMvcApp.Models;
using SampleMvcApp.Services;
using Xunit;

namespace SampleMvcApp.Tests;

public sealed class DnsZoneFileRendererTests
{
    [Fact]
    public void Render_EmitsZoneAuthorityAndRecords()
    {
        var records = new[]
        {
            new DomainDnsRecord { Name = "@", Type = "A", Value = "192.0.2.10", TtlSeconds = 300 },
            new DomainDnsRecord { Name = "www", Type = "CNAME", Value = "example.net", TtlSeconds = 600 },
            new DomainDnsRecord { Name = "@", Type = "TXT", Value = "v=spf1 -all", TtlSeconds = 3600 }
        };

        var zone = DnsZoneFileRenderer.Render("Example.org", records, ["ns1.example.org"]);

        Assert.Contains("$ORIGIN example.org.", zone);
        Assert.Contains("@ IN SOA ns1.example.org. hostmaster.example.org.", zone);
        Assert.Contains("@ IN NS ns1.example.org.", zone);
        Assert.Contains("@ 300 IN A 192.0.2.10", zone);
        Assert.Contains("www.example.org. 600 IN CNAME example.net.", zone);
        Assert.Contains("@ 3600 IN TXT \"v=spf1 -all\"", zone);
    }

    [Fact]
    public void Render_NormalizesMxAndNsTargetsToAbsoluteNames()
    {
        var records = new[]
        {
            new DomainDnsRecord { Name = "@", Type = "MX", Value = "10 mail.example.org", TtlSeconds = 3600 },
            new DomainDnsRecord { Name = "@", Type = "NS", Value = "ns2.example.org", TtlSeconds = 3600 }
        };

        var zone = DnsZoneFileRenderer.Render("example.org", records, ["ns1.example.org"]);

        Assert.Contains("@ 3600 IN MX 10 mail.example.org.", zone);
        Assert.Contains("@ 3600 IN NS ns2.example.org.", zone);
    }

    [Fact]
    public void Render_UsesEveryConfiguredNameserverAndSelectsStableSoaPrimary()
    {
        var zone = DnsZoneFileRenderer.Render(
            "example.org",
            Array.Empty<DomainDnsRecord>(),
            ["ns2.example.org", "ns1.example.org"]);

        Assert.Contains("@ IN SOA ns1.example.org. hostmaster.example.org.", zone);
        Assert.Contains("@ IN NS ns1.example.org.", zone);
        Assert.Contains("@ IN NS ns2.example.org.", zone);
    }

    [Fact]
    public void Render_QuotesAndEscapesTxtValues()
    {
        var records = new[]
        {
            new DomainDnsRecord { Name = "@", Type = "TXT", Value = "say \"hello\"" }
        };

        var zone = DnsZoneFileRenderer.Render("example.org", records, ["ns1.example.org"]);

        Assert.Contains("@ 3600 IN TXT \"say \\\"hello\\\"\"", zone);
    }

    [Theory]
    [InlineData("")]
    [InlineData("bad domain")]
    [InlineData("-invalid.example")]
    [InlineData("example..org")]
    public void Render_RejectsInvalidDomain(string domain)
    {
        Assert.Throws<ArgumentException>(() =>
            DnsZoneFileRenderer.Render(domain, Array.Empty<DomainDnsRecord>(), ["ns1.example.org"]));
    }
}
