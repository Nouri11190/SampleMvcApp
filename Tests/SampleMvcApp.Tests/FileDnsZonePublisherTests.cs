using Microsoft.Extensions.Configuration;
using SampleMvcApp.Services;
using Xunit;

namespace SampleMvcApp.Tests;

public sealed class FileDnsZonePublisherTests
{
    [Fact]
    public async Task ReconcileAsync_IsDisabledWithoutExplicitDirectory()
    {
        var configuration = new ConfigurationBuilder().Build();
        var publisher = new FileDnsZonePublisher(configuration, new CoreDnsCorefileRenderer());

        var result = await publisher.ReconcileAsync(new Dictionary<string, string>());

        Assert.Equal("disabled", result.Status);
        Assert.Equal("disabled", result.CorefileStatus);
        Assert.Equal(0, result.PublishedZoneCount);
    }

    [Fact]
    public async Task ReconcileAsync_WritesOnlyApprovedZones()
    {
        var directory = Path.Combine(Path.GetTempPath(), "samplemvc-dns-" + Guid.NewGuid().ToString("N"));
        try
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["DNS_ZONE_PUBLISH_DIRECTORY"] = directory
                })
                .Build();
            var publisher = new FileDnsZonePublisher(configuration, new CoreDnsCorefileRenderer());

            var result = await publisher.ReconcileAsync(new Dictionary<string, string>
            {
                ["Example.test"] = "$ORIGIN example.test.\n"
            });

            Assert.Equal("published", result.Status);
            Assert.Equal("not_configured", result.CorefileStatus);
            Assert.Equal(1, result.PublishedZoneCount);
            Assert.Equal("$ORIGIN example.test.\n",
                await File.ReadAllTextAsync(Path.Combine(directory, "example.test.zone")));
            Assert.Equal(new[] { "example.test.zone" },
                Directory.GetFiles(directory).Select(Path.GetFileName));
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task ReconcileAsync_RegeneratesCorefileAndWithdrawsUnapprovedZones()
    {
        var directory = Path.Combine(Path.GetTempPath(), "samplemvc-dns-" + Guid.NewGuid().ToString("N"));
        var zoneDirectory = Path.Combine(directory, "zones");
        var corefilePath = Path.Combine(directory, "Corefile");
        try
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["DNS_ZONE_PUBLISH_DIRECTORY"] = zoneDirectory,
                    ["DNS_COREFILE_PATH"] = corefilePath
                })
                .Build();
            var publisher = new FileDnsZonePublisher(configuration, new CoreDnsCorefileRenderer());

            var first = await publisher.ReconcileAsync(new Dictionary<string, string>
            {
                ["beta.example.test"] = "$ORIGIN beta.example.test.\n",
                ["alpha.example.test"] = "$ORIGIN alpha.example.test.\n"
            });
            Assert.Equal(2, first.PublishedZoneCount);
            Assert.Equal(0, first.WithdrawnZoneCount);

            var second = await publisher.ReconcileAsync(new Dictionary<string, string>
            {
                ["alpha.example.test"] = "$ORIGIN alpha.example.test. updated\n"
            });

            Assert.Equal(1, second.PublishedZoneCount);
            Assert.Equal(1, second.WithdrawnZoneCount);
            var generated = await File.ReadAllTextAsync(corefilePath);
            Assert.Contains("auto alpha.example.test {", generated);
            Assert.DoesNotContain("beta.example.test", generated);
            Assert.False(File.Exists(Path.Combine(zoneDirectory, "beta.example.test.zone")));
            Assert.True(File.Exists(Path.Combine(zoneDirectory, "alpha.example.test.zone")));
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("../outside")]
    [InlineData("bad domain")]
    [InlineData("-bad.example")]
    public async Task ReconcileAsync_RejectsInvalidDomain(string domain)
    {
        var directory = Path.Combine(Path.GetTempPath(), "samplemvc-dns-" + Guid.NewGuid().ToString("N"));
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["DNS_ZONE_PUBLISH_DIRECTORY"] = directory
            })
            .Build();
        var publisher = new FileDnsZonePublisher(configuration, new CoreDnsCorefileRenderer());

        await Assert.ThrowsAsync<ArgumentException>(() =>
            publisher.ReconcileAsync(new Dictionary<string, string> { [domain] = "invalid" }));
        Assert.False(Directory.Exists(directory));
    }
}
