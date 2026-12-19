using System.Net;
using System.Security.Claims;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SampleMvcApp.Data;
using SampleMvcApp.Models;
using SampleMvcApp.Services;
using Xunit;

namespace SampleMvcApp.Tests;

public sealed class PortalStalwartProvisioningTests
{
    [Fact]
    public async Task DomainBecomesVerifiedOnlyAfterStalwartReturnsRemoteId()
    {
        await using var db = CreateDb();
        var customer = new CustomerAccount { AuthSubject = "auth0|owner", Email = "owner@example.net" };
        var domain = new HostedDomain
        {
            CustomerAccountId = customer.Id,
            Name = "owned.example.net",
            OwnershipVerifiedAt = DateTimeOffset.UtcNow
        };
        db.CustomerAccounts.Add(customer);
        db.HostedDomains.Add(domain);
        await db.SaveChangesAsync();

        var client = CreateClient(body => body.Contains("x:Domain/query", StringComparison.Ordinal)
            ? Json("""{"methodResponses":[["x:Domain/query",{"ids":[]},"samplemvcapp"]]}""")
            : Json("""{"methodResponses":[["x:Domain/set",{"created":{"new1":{"id":"remote-domain-1"}}},"samplemvcapp"]]}"""));
        var service = new PortalService(db, client);

        var result = await service.ProvisionDomainAsync(User("auth0|owner"), domain.Id);

        Assert.True(result.Succeeded);
        Assert.Equal("remote-domain-1", domain.StalwartDomainId);
        Assert.Equal(DomainStatus.Verified, domain.Status);
        Assert.Null(domain.ProvisioningError);
    }

    [Fact]
    public async Task MailboxBecomesActiveOnlyAfterStalwartConfirmsAccountId()
    {
        await using var db = CreateDb();
        var customer = new CustomerAccount { AuthSubject = "auth0|owner", Email = "owner@example.net" };
        var domain = new HostedDomain
        {
            CustomerAccountId = customer.Id,
            Name = "owned.example.net",
            OwnershipVerifiedAt = DateTimeOffset.UtcNow,
            StalwartDomainId = "remote-domain-1"
        };
        var mailbox = new Mailbox { HostedDomainId = domain.Id, LocalPart = "info" };
        db.CustomerAccounts.Add(customer);
        db.HostedDomains.Add(domain);
        db.Mailboxes.Add(mailbox);
        await db.SaveChangesAsync();

        var client = CreateClient(body => body.Contains("x:Account/query", StringComparison.Ordinal)
            ? Json("""{"methodResponses":[["x:Account/query",{"ids":[]},"samplemvcapp"]]}""")
            : Json("""{"methodResponses":[["x:Account/set",{"created":{"new1":{"id":"remote-account-1"}}},"samplemvcapp"]]}"""));
        var service = new PortalService(db, client);

        var result = await service.ProvisionMailboxAsync(User("auth0|owner"), mailbox.Id, "A-long-test-password-123!");

        Assert.True(result.Succeeded);
        Assert.Equal("remote-account-1", mailbox.StalwartAccountId);
        Assert.Equal(MailboxStatus.Active, mailbox.Status);
        Assert.Null(mailbox.ProvisioningError);
    }

    [Fact]
    public async Task FailedRemoteMailboxCreationNeverMarksMailboxActive()
    {
        await using var db = CreateDb();
        var customer = new CustomerAccount { AuthSubject = "auth0|owner", Email = "owner@example.net" };
        var domain = new HostedDomain
        {
            CustomerAccountId = customer.Id,
            Name = "owned.example.net",
            OwnershipVerifiedAt = DateTimeOffset.UtcNow,
            StalwartDomainId = "remote-domain-1"
        };
        var mailbox = new Mailbox { HostedDomainId = domain.Id, LocalPart = "info" };
        db.CustomerAccounts.Add(customer);
        db.HostedDomains.Add(domain);
        db.Mailboxes.Add(mailbox);
        await db.SaveChangesAsync();

        var client = CreateClient(body => body.Contains("x:Account/query", StringComparison.Ordinal)
            ? Json("""{"methodResponses":[["x:Account/query",{"ids":[]},"samplemvcapp"]]}""")
            : Json("""{"methodResponses":[["x:Account/set",{"notCreated":{"new1":{"type":"forbidden","description":"Permission denied."}}},"samplemvcapp"]]}"""));
        var service = new PortalService(db, client);

        var result = await service.ProvisionMailboxAsync(User("auth0|owner"), mailbox.Id, "A-long-test-password-123!");

        Assert.False(result.Succeeded);
        Assert.Null(mailbox.StalwartAccountId);
        Assert.Equal(MailboxStatus.Failed, mailbox.Status);
        Assert.Contains("Permission denied", mailbox.ProvisioningError);
    }

    private static AppDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"stalwart-portal-tests-{Guid.NewGuid()}")
            .Options;
        return new AppDbContext(options);
    }

    private static ClaimsPrincipal User(string subject) => new(new ClaimsIdentity(
        new[] { new Claim("sub", subject), new Claim("email", "owner@example.net") }, "test"));

    private static StalwartProvisioningClient CreateClient(Func<string, HttpResponseMessage> responseFactory)
    {
        var values = new Dictionary<string, string?>
        {
            ["STALWART_PROVISIONING_ENABLED"] = "true",
            ["STALWART_BASE_URL"] = "https://mail.owned.example.net",
            ["STALWART_API_TOKEN"] = "test-token"
        };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        return new StalwartProvisioningClient(new HttpClient(new StubHandler(responseFactory)), configuration);
    }

    private static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class StubHandler(Func<string, HttpResponseMessage> responseFactory) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            return responseFactory(body);
        }
    }
}
