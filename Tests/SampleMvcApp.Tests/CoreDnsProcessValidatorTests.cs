using Microsoft.Extensions.Configuration;
using SampleMvcApp.Models;
using SampleMvcApp.Services;
using Xunit;

namespace SampleMvcApp.Tests;

public sealed class CoreDnsProcessValidatorTests
{
    [Fact]
    public async Task ValidateAsync_StartsCoreDnsWithApplicationGeneratedZone()
    {
        const string executable = "/usr/local/bin/coredns";
        if (!File.Exists(executable))
            return; // GitHub Actions installs the pinned binary before running this suite.

        var renderer = new CoreDnsCorefileRenderer();
        var validator = new CoreDnsProcessValidator(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["DNS_COREDNS_EXECUTABLE"] = executable
            })
            .Build());

        var records = new[]
        {
            new DomainDnsRecord { Name = "@", Type = "MX", Value = "10 mail.example.test", TtlSeconds = 3600 },
            new DomainDnsRecord { Name = "ns1", Type = "A", Value = "192.0.2.53", TtlSeconds = 3600 },
            new DomainDnsRecord { Name = "mail", Type = "A", Value = "192.0.2.25", TtlSeconds = 3600 }
        };
        var zone = DnsZoneFileRenderer.Render("example.test", records, ["ns1.example.test"]);

        await validator.ValidateAsync(
            renderer.Render(["example.test"]),
            new Dictionary<string, string> { ["example.test"] = zone });
    }
}
