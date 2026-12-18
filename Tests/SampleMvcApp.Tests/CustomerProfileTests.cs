using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SampleMvcApp.Data;
using SampleMvcApp.Models;
using SampleMvcApp.Services;
using Xunit;

namespace SampleMvcApp.Tests;

public sealed class CustomerProfileTests
{
    [Fact]
    public async Task UpdateProfileAsync_UpdatesOnlyTheAuthenticatedCustomersContactDetails()
    {
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var customer = new CustomerAccount
        {
            AuthSubject = "auth0|customer-a",
            DisplayName = "Original",
            Email = "old@example.com"
        };
        var other = new CustomerAccount { AuthSubject = "auth0|customer-b", DisplayName = "Other" };
        db.CustomerAccounts.AddRange(customer, other);
        await db.SaveChangesAsync();

        var service = new PortalService(db);
        await service.UpdateProfileAsync(User("auth0|customer-a"), new CustomerProfileInput
        {
            DisplayName = "  New Name ",
            Email = " NEW@EXAMPLE.COM ",
            Phone = " +234 800 000 0000 ",
            CompanyName = " Example Ltd "
        });

        Assert.Equal("New Name", customer.DisplayName);
        Assert.Equal("new@example.com", customer.Email);
        Assert.Equal("+234 800 000 0000", customer.Phone);
        Assert.Equal("Example Ltd", customer.CompanyName);
        Assert.Equal("Other", other.DisplayName);
    }

    [Fact]
    public void CustomerProfileInput_RejectsInvalidEmailAndOverlongFields()
    {
        var input = new CustomerProfileInput
        {
            DisplayName = new string('x', 161),
            Email = "not-an-email",
            Phone = new string('1', 33),
            CompanyName = new string('c', 161)
        };
        var results = new List<ValidationResult>();
        Assert.False(Validator.TryValidateObject(input, new ValidationContext(input), results, true));
        Assert.Contains(results, x => x.MemberNames.Contains(nameof(CustomerProfileInput.Email)));
        Assert.Contains(results, x => x.MemberNames.Contains(nameof(CustomerProfileInput.DisplayName)));
    }

    private static ClaimsPrincipal User(string subject) => new(new ClaimsIdentity(
        new[] { new Claim("sub", subject), new Claim("email", "login@example.com") }, "test"));
}