using Microsoft.Extensions.Configuration;
using SampleMvcApp.Services;
using Xunit;

namespace SampleMvcApp.Tests;

public sealed class FileDnsZonePublisherTests
{
    [Fact]
    public async Task PublishAsync_IsDisabledWithoutExplicitDirectory()
    {
        var configuration = new ConfigurationBuilder().Build();
        var publisher = new FileDnsZonePublisher(configuration, new CoreDnsCorefileRenderer());

        var result = await publisher.PublishAsync("example.test", "$ORIGIN example.test.");

        Assert.Equal("disabled", result.Status);
        Assert.Equal("disabled", result.CorefileStatus);
        Assert.Null(result.PublishedFile);
    }

    [Fact]
    public async Task PublishAsync_AtomicallyWritesZoneWhenCorefileIsNotConfigured()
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

            var result = await publisher.PublishAsync("Example.test", "$ORIGIN example.test.\n");

            Assert.Equal("published", result.Status);
            Assert.Equal("not_configured", result.CorefileStatus);
            Assert.Equal("$ORIGIN example.test.\n", await File.ReadAllTextAsync(result.PublishedFile!));
            Assert.Equal(new[] { "example.test.zone" }, Directory.GetFiles(directory).Select(Path.GetFileName));
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task PublishAsync_RegeneratesCorefileFromAllPublishedZones()
    {
        var directory = Path.Combine(Path.GetTempPath(), "samplemvc-dns-" + Guid.NewGuid().ToString("N"));
        var corefilePath = Path.Combine(directory, "Corefile");
        try
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["DNS_ZONE_PUBLISH_DIRECTORY"] = Path.Combine(directory, "zones"),
                    ["DNS_COREFILE_PATH"] = corefilePath
                })
                .Build();
            var publisher = new FileDnsZonePublisher(configuration, new CoreDnsCorefileRenderer());

            var first = await publisher.PublishAsync("beta.example.test", "$ORIGIN beta.example.test.\n");
            var second = await publisher.PublishAsync("Alpha.example.test.", "$ORIGIN alpha.example.test.\n");

            Assert.Equal("published", first.CorefileStatus);
            Assert.Equal("published", second.CorefileStatus);
            var generated = await File.ReadAllTextAsync(corefilePath);
            Assert.Contains("auto alpha.example.test beta.example.test {", generated);
            Assert.Equal(
                new[] { "alpha.example.test.zone", "beta.example.test.zone" },
                Directory.GetFiles(Path.Combine(directory, "zones")).Select(Path.GetFileName).OrderBy(x => x));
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
    public async Task PublishAsync_RejectsInvalidDomain(string domain)
    {
        var directory = Path.Combine(Path.GetTempPath(), "samplemvc-dns-" + Guid.NewGuid().ToString("N"));
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["DNS_ZONE_PUBLISH_DIRECTORY"] = directory
            })
            .Build();
        var publisher = new FileDnsZonePublisher(configuration, new CoreDnsCorefileRenderer());

        await Assert.ThrowsAsync<ArgumentException>(() => publisher.PublishAsync(domain, "invalid"));
        Assert.False(Directory.Exists(directory));
    }
}
