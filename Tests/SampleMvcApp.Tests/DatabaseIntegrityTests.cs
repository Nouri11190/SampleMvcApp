using Microsoft.EntityFrameworkCore;
using SampleMvcApp.Data;
using SampleMvcApp.Models;
using Xunit;

namespace SampleMvcApp.Tests;

public sealed class DatabaseIntegrityTests
{
    [Fact]
    public void Model_DeclaresUniqueIndexesForAccountsDomainsAndMailboxes()
    {
        using var db = CreateDb();
        var account = db.Model.FindEntityType(typeof(CustomerAccount))!;
        var domain = db.Model.FindEntityType(typeof(HostedDomain))!;
        var mailbox = db.Model.FindEntityType(typeof(Mailbox))!;

        Assert.Contains(account.GetIndexes(), index =>
            index.IsUnique && index.Properties.Select(property => property.Name).SequenceEqual(new[] { nameof(CustomerAccount.AuthSubject) }));
        Assert.Contains(domain.GetIndexes(), index =>
            index.IsUnique && index.Properties.Select(property => property.Name).SequenceEqual(new[] { nameof(HostedDomain.Name) }));
        Assert.Contains(mailbox.GetIndexes(), index =>
            index.IsUnique && index.Properties.Select(property => property.Name).SequenceEqual(new[] { nameof(Mailbox.HostedDomainId), nameof(Mailbox.LocalPart) }));
    }

    private static AppDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"integrity-tests-{Guid.NewGuid()}")
            .Options;
        return new AppDbContext(options);
    }
}
