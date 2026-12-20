using SampleMvcApp.Services;
using Xunit;

namespace SampleMvcApp.Tests;

public sealed class CoreDnsCorefileRendererTests
{
    private readonly CoreDnsCorefileRenderer _renderer = new();

    [Fact]
    public void Render_WithNoApprovedZones_DoesNotEnableAnAuthoritativeZone()
    {
        var result = _renderer.Render(Array.Empty<string>());

        Assert.Equal(".:53 {\n    errors\n    log\n    health :8080\n    ready :8181\n}\n", result);
        Assert.DoesNotContain("auto ", result);
    }

    [Fact]
    public void Render_NormalizesAndSortsApprovedZones()
    {
        var result = _renderer.Render(new[] { "Example.test.", "lab.test" });

        Assert.Contains("auto example.test lab.test {", result);
        Assert.Contains("reload 30s\n    auto", result);
        Assert.Contains("directory /etc/coredns/zones ^(.*)\\.zone$ {1}", result);
        Assert.EndsWith("    health :8080\n    ready :8181\n}\n", result);
    }

    [Theory]
    [InlineData("../outside")]
    [InlineData("bad domain")]
    [InlineData("-bad.example")]
    [InlineData("bad-.example")]
    [InlineData("*.example.test")]
    [InlineData("example..test")]
    [InlineData("")]
    public void Render_RejectsInvalidZones(string zone)
    {
        Assert.Throws<ArgumentException>(() => _renderer.Render(new[] { zone }));
    }

    [Fact]
    public void Render_RejectsDuplicatesAfterNormalization()
    {
        Assert.Throws<ArgumentException>(() =>
            _renderer.Render(new[] { "Example.test", "example.test." }));
    }
}
