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
        var publisher = new FileDnsZonePublisher(configuration, new CoreDnsCorefileRenderer(), new AcceptingDnsConfigValidator());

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
            var publisher = new FileDnsZonePublisher(configuration, new CoreDnsCorefileRenderer(), new AcceptingDnsConfigValidator());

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
            var publisher = new FileDnsZonePublisher(configuration, new CoreDnsCorefileRenderer(), new AcceptingDnsConfigValidator());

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
            Assert.Contains("alpha.example.test:53 {", generated);
            Assert.Contains("file /etc/coredns/zones/alpha.example.test.zone", generated);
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

    [Fact]
    public async Task ReconcileAsync_DoesNotReplaceActiveFilesWhenCoreDnsValidationFails()
    {
        var directory = Path.Combine(Path.GetTempPath(), "samplemvc-dns-" + Guid.NewGuid().ToString("N"));
        var zoneDirectory = Path.Combine(directory, "zones");
        var corefilePath = Path.Combine(directory, "Corefile");
        Directory.CreateDirectory(zoneDirectory);
        await File.WriteAllTextAsync(corefilePath, "existing active config");
        await File.WriteAllTextAsync(Path.Combine(zoneDirectory, "old.example.test.zone"), "existing zone");
        try
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["DNS_ZONE_PUBLISH_DIRECTORY"] = zoneDirectory,
                    ["DNS_COREFILE_PATH"] = corefilePath
                })
                .Build();
            var publisher = new FileDnsZonePublisher(
                configuration, new CoreDnsCorefileRenderer(), new RejectingDnsConfigValidator());

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                publisher.ReconcileAsync(new Dictionary<string, string>
                {
                    ["new.example.test"] = "$ORIGIN new.example.test.\n"
                }));

            Assert.Equal("existing active config", await File.ReadAllTextAsync(corefilePath));
            Assert.Equal("existing zone", await File.ReadAllTextAsync(Path.Combine(zoneDirectory, "old.example.test.zone")));
            Assert.False(File.Exists(Path.Combine(zoneDirectory, "new.example.test.zone")));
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
        var publisher = new FileDnsZonePublisher(configuration, new CoreDnsCorefileRenderer(), new AcceptingDnsConfigValidator());

        await Assert.ThrowsAsync<ArgumentException>(() =>
            publisher.ReconcileAsync(new Dictionary<string, string> { [domain] = "invalid" }));
        Assert.False(Directory.Exists(directory));
    }
}

internal sealed class AcceptingDnsConfigValidator : ICoreDnsConfigValidator
{
    public Task ValidateAsync(string corefile, IReadOnlyDictionary<string, string> zones, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}

internal sealed class RejectingDnsConfigValidator : ICoreDnsConfigValidator
{
    public Task ValidateAsync(string corefile, IReadOnlyDictionary<string, string> zones, CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException("CoreDNS rejected staged configuration.");
}
