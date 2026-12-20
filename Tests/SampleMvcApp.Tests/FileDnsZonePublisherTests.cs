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
        var publisher = new FileDnsZonePublisher(configuration);

        var result = await publisher.PublishAsync("example.test", "$ORIGIN example.test.");

        Assert.Equal("disabled", result.Status);
        Assert.Null(result.PublishedFile);
    }

    [Fact]
    public async Task PublishAsync_AtomicallyWritesZoneIntoConfiguredDirectory()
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
            var publisher = new FileDnsZonePublisher(configuration);

            var result = await publisher.PublishAsync("Example.test", "$ORIGIN example.test.\n");

            Assert.Equal("published", result.Status);
            Assert.Equal("$ORIGIN example.test.\n", await File.ReadAllTextAsync(result.PublishedFile!));
            Assert.Equal(new[] { "example.test.zone" }, Directory.GetFiles(directory).Select(Path.GetFileName));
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
        var publisher = new FileDnsZonePublisher(configuration);

        await Assert.ThrowsAsync<ArgumentException>(() => publisher.PublishAsync(domain, "invalid"));
        Assert.False(Directory.Exists(directory));
    }
}
