using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SampleMvcApp.Data;
using SampleMvcApp.Models;
using SampleMvcApp.Services;
using Xunit;

namespace SampleMvcApp.Tests;

public sealed class MailboxDeleteTests
{
    [Fact]
    public async Task DeleteMailboxAsync_DeletesMailboxOwnedByCurrentCustomer()
    {
        await using var db = CreateDb();
        var customer = new CustomerAccount { AuthSubject = "auth0|customer" };
        db.CustomerAccounts.Add(customer);
        var domain = new HostedDomain { CustomerAccountId = customer.Id, Name = "owned.example" };
        db.HostedDomains.Add(domain);
        var mailbox = new Mailbox { HostedDomainId = domain.Id, LocalPart = "info" };
        db.Mailboxes.Add(mailbox);
        await db.SaveChangesAsync();

        await new PortalService(db).DeleteMailboxAsync(User("auth0|customer"), mailbox.Id);

        Assert.Empty(await db.Mailboxes.ToListAsync());
        Assert.Single(await db.HostedDomains.ToListAsync());
    }

    [Fact]
    public async Task DeleteMailboxAsync_RejectsMailboxOwnedByAnotherCustomer()
    {
        await using var db = CreateDb();
        var customer = new CustomerAccount { AuthSubject = "auth0|owner" };
        db.CustomerAccounts.Add(customer);
        var domain = new HostedDomain { CustomerAccountId = customer.Id, Name = "owned.example" };
        db.HostedDomains.Add(domain);
        var mailbox = new Mailbox { HostedDomainId = domain.Id, LocalPart = "info" };
        db.Mailboxes.Add(mailbox);
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new PortalService(db).DeleteMailboxAsync(User("auth0|other"), mailbox.Id));
        Assert.Single(await db.Mailboxes.ToListAsync());
    }

    private static AppDbContext CreateDb() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private static ClaimsPrincipal User(string sub) => new(new ClaimsIdentity(
        new[] { new Claim("sub", sub) }, "test"));
}