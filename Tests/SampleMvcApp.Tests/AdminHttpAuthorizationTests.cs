using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SampleMvcApp.Data;
using Xunit;

namespace SampleMvcApp.Tests;

public sealed class AdminHttpAuthorizationTests
{
    [Theory]
    [InlineData("/admin")]
    [InlineData("/admin/customers")]
    [InlineData("/admin/domains")]
    [InlineData("/admin/mailboxes")]
    public async Task AdminEndpoints_RejectUnauthenticatedRequests(string path)
    {
        using var factory = new AdminTestApplication("auth0|owner");
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync(path);

        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("/admin")]
    [InlineData("/admin/customers")]
    [InlineData("/admin/domains")]
    [InlineData("/admin/mailboxes")]
    public async Task AdminEndpoints_RejectAuthenticatedCustomers(string path)
    {
        using var factory = new AdminTestApplication("auth0|owner");
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("X-Test-Subject", "auth0|customer");

        var response = await client.GetAsync(path);

        Assert.Equal(System.Net.HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("/admin")]
    [InlineData("/admin/customers")]
    [InlineData("/admin/domains")]
    [InlineData("/admin/mailboxes")]
    public async Task AdminEndpoints_AllowConfiguredOwner(string path)
    {
        using var factory = new AdminTestApplication("auth0|owner");
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("X-Test-Subject", "auth0|owner");

        var response = await client.GetAsync(path);

        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task AdminEndpoint_DeniesEveryoneWhenOwnerIsNotConfigured()
    {
        using var factory = new AdminTestApplication(null);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("X-Test-Subject", "auth0|owner");

        var response = await client.GetAsync("/admin");

        Assert.Equal(System.Net.HttpStatusCode.Forbidden, response.StatusCode);
    }

    private sealed class AdminTestApplication(string? ownerSubject) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("ADMIN_AUTH0_SUBJECT", ownerSubject ?? "");
            builder.UseSetting("DATABASE_URL", "");
            builder.ConfigureTestServices(services =>
            {
                services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = "Test";
                    options.DefaultChallengeScheme = "Test";
                    options.DefaultForbidScheme = "Test";
                }).AddScheme<AuthenticationSchemeOptions, HeaderAuthenticationHandler>("Test", _ => { });

                services.RemoveAll<AppDbContext>();
                services.RemoveAll<DbContextOptions<AppDbContext>>();
                services.AddDbContext<AppDbContext>(options =>
                    options.UseInMemoryDatabase($"admin-http-{Guid.NewGuid()}"));
            });
        }
    }

    private sealed class HeaderAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var subject = Request.Headers["X-Test-Subject"].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(subject))
                return Task.FromResult(AuthenticateResult.NoResult());

            var claims = new[]
            {
                new Claim("sub", subject),
                new Claim(ClaimTypes.NameIdentifier, subject)
            };
            var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name));
            var ticket = new AuthenticationTicket(principal, Scheme.Name);
            return Task.FromResult(AuthenticateResult.Success(ticket));
        }
    }
}
