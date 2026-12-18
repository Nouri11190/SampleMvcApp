using Xunit;
using SampleMvcApp.Services;

namespace SampleMvcApp.Tests;

public class AddressValidatorTests
{
    [Theory]
    [InlineData("Example.COM", "example.com")]
    [InlineData("  example.com. ", "example.com")]
    [InlineData("bücher.de", "xn--bcher-kva.de")]
    public void NormalizeDomain_AcceptsValidDomains(string input, string expected)
    {
        Assert.Equal(expected, AddressValidator.NormalizeDomain(input));
    }

    [Theory]
    [InlineData("")]
    [InlineData("localhost")]
    [InlineData("-example.com")]
    [InlineData("example-.com")]
    [InlineData("example..com")]
    [InlineData("bad_domain.com")]
    [InlineData("https://example.com")]
    public void NormalizeDomain_RejectsInvalidDomains(string input)
    {
        Assert.Throws<InvalidOperationException>(() => AddressValidator.NormalizeDomain(input));
    }

    [Theory]
    [InlineData("Admin", "admin")]
    [InlineData("first.last", "first.last")]
    [InlineData("sales+team", "sales+team")]
    [InlineData("user_name", "user_name")]
    public void NormalizeMailboxLocalPart_AcceptsValidValues(string input, string expected)
    {
        Assert.Equal(expected, AddressValidator.NormalizeMailboxLocalPart(input));
    }

    [Theory]
    [InlineData("")]
    [InlineData(".leading")]
    [InlineData("trailing.")]
    [InlineData("two..dots")]
    [InlineData("has space")]
    [InlineData("user@domain")]
    [InlineData("-leading")]
    public void NormalizeMailboxLocalPart_RejectsInvalidValues(string input)
    {
        Assert.Throws<InvalidOperationException>(() => AddressValidator.NormalizeMailboxLocalPart(input));
    }

    [Fact]
    public void NormalizeMailboxLocalPart_RejectsMoreThan64Characters()
    {
        Assert.Throws<InvalidOperationException>(() =>
            AddressValidator.NormalizeMailboxLocalPart(new string('a', 65)));
    }
}
