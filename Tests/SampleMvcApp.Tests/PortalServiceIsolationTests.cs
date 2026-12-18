using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SampleMvcApp.Data;
using SampleMvcApp.Models;
using SampleMvcApp.Services;
using Xunit;

namespace SampleMvcApp.Tests;

public sealed class PortalServiceIsolationTests
{
    [Fact]
    public async Task GetDomainsAsync_ReturnsOnlyTheSignedInCustomersDomains()
    {
        await using var db = CreateDb();
        var first = new CustomerAccount { AuthSubject = "auth0|customer-one", Email = "one@example.com" };
        var second = new CustomerAccount { AuthSubject = "auth0|customer-two", Email = "two@example.com" };
        db.CustomerAccounts.AddRange(first, second);
        db.HostedDomains.AddRange(
            new HostedDomain { CustomerAccountId = first.Id, Name = "one.example" },
            new HostedDomain { CustomerAccountId = second.Id, Name = "two.example" });
        await db.SaveChangesAsync();

        var service = new PortalService(db);
        var result = await service.GetDomainsAsync(User("auth0|customer-one"));

        Assert.Single(result);
        Assert.Equal("one.example", result[0].Name);
        Assert.Equal(first.Id, result[0].CustomerAccountId);
    }

    [Fact]
    public async Task AddMailboxAsync_RejectsDomainOwnedByAnotherCustomer()
    {
        await using var db = CreateDb();
        var owner = new CustomerAccount { AuthSubject = "auth0|domain-owner", Email = "owner@example.com" };
        db.CustomerAccounts.Add(owner);
        var foreignDomain = new HostedDomain { CustomerAccountId = owner.Id, Name = "private.example" };
        db.HostedDomains.Add(foreignDomain);
        await db.SaveChangesAsync();

        var service = new PortalService(db);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.AddMailboxAsync(User("auth0|attacker"), foreignDomain.Id, "intruder"));
        Assert.Empty(await db.Mailboxes.ToListAsync());
    }

    [Fact]
    public async Task AddMailboxAsync_CreatesMailboxOnlyForCustomersOwnDomain()
    {
        await using var db = CreateDb();
        var account = new CustomerAccount { AuthSubject = "auth0|customer", Email = "customer@example.com" };
        db.CustomerAccounts.Add(account);
        var domain = new HostedDomain { CustomerAccountId = account.Id, Name = "customer.example" };
        db.HostedDomains.Add(domain);
        await db.SaveChangesAsync();

        var service = new PortalService(db);
        await service.AddMailboxAsync(User("auth0|customer"), domain.Id, "Support");

        var mailbox = await db.Mailboxes.SingleAsync();
        Assert.Equal(domain.Id, mailbox.HostedDomainId);
        Assert.Equal("support", mailbox.LocalPart);
        Assert.Equal(MailboxStatus.PendingProvisioning, mailbox.Status);
    }

    [Fact]
    public async Task UpdateDomainDnsStatusAsync_UpdatesOnlyTheSignedInCustomersDomain()
    {
        await using var db = CreateDb();
        var account = new CustomerAccount { AuthSubject = "auth0|dns-owner", Email = "owner@example.com" };
        db.CustomerAccounts.Add(account);
        var domain = new HostedDomain { CustomerAccountId = account.Id, Name = "dns-owner.example" };
        db.HostedDomains.Add(domain);
        await db.SaveChangesAsync();

        var service = new PortalService(db);
        await service.UpdateDomainDnsStatusAsync(User("auth0|dns-owner"), domain.Id, DnsVerificationStatus.Verified);

        Assert.Equal(DnsVerificationStatus.Verified, domain.DnsStatus);
        Assert.Equal(DomainStatus.PendingDns, domain.Status);
    }

    [Fact]
    public async Task UpdateDomainDnsStatusAsync_RejectsAnotherCustomersDomain()
    {
        await using var db = CreateDb();
        var owner = new CustomerAccount { AuthSubject = "auth0|real-owner", Email = "owner@example.com" };
        db.CustomerAccounts.Add(owner);
        var domain = new HostedDomain { CustomerAccountId = owner.Id, Name = "private-dns.example" };
        db.HostedDomains.Add(domain);
        await db.SaveChangesAsync();

        var service = new PortalService(db);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.UpdateDomainDnsStatusAsync(User("auth0|other-customer"), domain.Id, DnsVerificationStatus.Verified));

        Assert.Equal(DnsVerificationStatus.NotChecked, domain.DnsStatus);
        Assert.Equal(DomainStatus.PendingDns, domain.Status);
    }

    private static AppDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"portal-tests-{Guid.NewGuid()}")
            .Options;
        return new AppDbContext(options);
    }

    private static ClaimsPrincipal User(string subject) => new(new ClaimsIdentity(
        new[] { new Claim("sub", subject), new Claim("email", "test@example.com") }, "test"));
}
