using System.Security.Claims;
using SampleMvcApp.Security;
using Xunit;

namespace SampleMvcApp.Tests;

public sealed class OwnerAuthorizationTests
{
    [Fact]
    public void IsOwner_AllowsExactConfiguredSubject()
    {
        var user = Principal(new Claim("sub", "auth0|owner-123"));
        Assert.True(OwnerAuthorization.IsOwner(user, "auth0|owner-123"));
    }

    [Fact]
    public void IsOwner_RejectsDifferentSubject()
    {
        var user = Principal(new Claim("sub", "auth0|customer-456"));
        Assert.False(OwnerAuthorization.IsOwner(user, "auth0|owner-123"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void IsOwner_RejectsMissingOwnerConfiguration(string? configuredSubject)
    {
        var user = Principal(new Claim("sub", "auth0|owner-123"));
        Assert.False(OwnerAuthorization.IsOwner(user, configuredSubject));
    }

    [Fact]
    public void IsOwner_UsesNameIdentifierWhenSubIsAbsent()
    {
        var user = Principal(new Claim(ClaimTypes.NameIdentifier, "auth0|owner-123"));
        Assert.True(OwnerAuthorization.IsOwner(user, "auth0|owner-123"));
    }

    [Fact]
    public void IsOwner_RejectsMissingUserSubject()
    {
        var user = Principal(new Claim(ClaimTypes.Email, "owner@example.com"));
        Assert.False(OwnerAuthorization.IsOwner(user, "auth0|owner-123"));
    }

    private static ClaimsPrincipal Principal(params Claim[] claims) =>
        new(new ClaimsIdentity(claims, "test"));
}
