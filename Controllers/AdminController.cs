using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SampleMvcApp.Data;
using SampleMvcApp.Models;

namespace SampleMvcApp.Controllers;

[Authorize(Policy = "OwnerOnly")]
[Route("admin")]
public sealed class AdminController(ILogger<AdminController> logger, IConfiguration configuration) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var db = HttpContext.RequestServices.GetService<AppDbContext>();
        if (db is null) return DatabaseUnavailable();
        try
        {
            var mailServerService = HttpContext.RequestServices.GetService<SampleMvcApp.Services.StalwartHealthService>();
            var mailServer = mailServerService is null
                ? new SampleMvcApp.Services.StalwartHealthResult("not_configured", false, false, null, "Stalwart health service is unavailable.")
                : await mailServerService.CheckAsync(HttpContext.RequestAborted);
            var model = new AdminDashboardViewModel(
                await db.CustomerAccounts.CountAsync(),
                await db.HostedDomains.CountAsync(),
                await db.Mailboxes.CountAsync(),
                await db.HostedDomains.CountAsync(x => x.Status == DomainStatus.Active),
                await db.Mailboxes.CountAsync(x => x.Status == MailboxStatus.Active),
                await db.HostedDomains.CountAsync(x => x.Status != DomainStatus.Active),
                await db.Mailboxes.CountAsync(x => x.Status != MailboxStatus.Active),
                await db.HostedDomains.CountAsync(x => x.DnsStatus == DnsVerificationStatus.Verified),
                await db.HostedDomains.CountAsync(x => x.DnsStatus == DnsVerificationStatus.NotChecked),
                await db.Database.CanConnectAsync(),
                await db.CustomerAccounts.AsNoTracking().OrderByDescending(x => x.CreatedAt).Take(5)
                    .Select(x => new AdminRecentCustomer(x.DisplayName, x.Email, x.CreatedAt)).ToListAsync(),
                await db.HostedDomains.AsNoTracking().OrderByDescending(x => x.CreatedAt).Take(5)
                    .Select(x => new AdminRecentDomain(x.Name, x.CustomerAccount!.Email, x.Status.ToString(), x.DnsStatus.ToString(), x.CreatedAt)).ToListAsync(),
                await db.Mailboxes.AsNoTracking().OrderByDescending(x => x.CreatedAt).Take(5)
                    .Select(x => new AdminRecentMailbox(x.LocalPart + "@" + x.HostedDomain!.Name, x.HostedDomain.CustomerAccount!.Email, x.Status.ToString(), x.CreatedAt)).ToListAsync(),
                mailServer);
            return View(model);
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException or TimeoutException)
        {
            logger.LogError(ex, "Owner dashboard query failed.");
            return DatabaseUnavailable();
        }
    }

    [HttpGet("customers")]
    public async Task<IActionResult> Customers()
    {
        var db = HttpContext.RequestServices.GetService<AppDbContext>();
        if (db is null) return DatabaseUnavailable();
        try
        {
            var rows = await db.CustomerAccounts.AsNoTracking().OrderByDescending(x => x.CreatedAt)
                .Select(x => new AdminCustomerRow(x.Id, x.DisplayName, x.Email, x.CreatedAt, x.Domains.Count, x.Domains.SelectMany(d => d.Mailboxes).Count()))
                .ToListAsync();
            return View(rows);
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException or TimeoutException) { logger.LogError(ex, "Owner customer query failed."); return DatabaseUnavailable(); }
    }

    [HttpGet("domains")]
    public async Task<IActionResult> Domains()
    {
        var db = HttpContext.RequestServices.GetService<AppDbContext>();
        if (db is null) return DatabaseUnavailable();
        try
        {
            var rows = await db.HostedDomains.AsNoTracking().OrderByDescending(x => x.CreatedAt)
                .Select(x => new AdminDomainRow(x.Id, x.Name, x.Status.ToString(), x.CustomerAccount!.Email, x.Mailboxes.Count, x.CreatedAt))
                .ToListAsync();
            return View(rows);
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException or TimeoutException) { logger.LogError(ex, "Owner domain query failed."); return DatabaseUnavailable(); }
    }

    [HttpGet("mailboxes")]
    public async Task<IActionResult> Mailboxes()
    {
        var db = HttpContext.RequestServices.GetService<AppDbContext>();
        if (db is null) return DatabaseUnavailable();
        try
        {
            var rows = await db.Mailboxes.AsNoTracking().OrderByDescending(x => x.CreatedAt)
                .Select(x => new AdminMailboxRow(x.Id, x.LocalPart + "@" + x.HostedDomain!.Name, x.Status.ToString(),
                    x.HostedDomain.CustomerAccount!.Email, x.QuotaBytes, x.UsedBytes, x.CreatedAt))
                .ToListAsync();
            return View(rows);
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException or TimeoutException) { logger.LogError(ex, "Owner mailbox query failed."); return DatabaseUnavailable(); }
    }

    [HttpGet("mail-server")]
    public async Task<IActionResult> MailServer(CancellationToken cancellationToken)
    {
        var healthService = HttpContext.RequestServices.GetService<SampleMvcApp.Services.StalwartHealthService>();
        var health = healthService is null
            ? new SampleMvcApp.Services.StalwartHealthResult("not_configured", false, false, null, "Stalwart health service is unavailable.")
            : await healthService.CheckAsync(cancellationToken);
        var model = new AdminMailServerViewModel(
            health,
            configuration.GetValue<bool>("STALWART_PROVISIONING_ENABLED"),
            !string.IsNullOrWhiteSpace(configuration["STALWART_BASE_URL"]));
        return View(model);
    }

    private IActionResult DatabaseUnavailable()
    {
        Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        return View("DatabaseUnavailable");
    }
}

public sealed record AdminDashboardViewModel(
    int CustomerCount, int DomainCount, int MailboxCount, int ActiveDomainCount, int ActiveMailboxCount,
    int DomainsNeedingAttention, int MailboxesNeedingAttention, int DnsVerifiedCount, int DnsNotCheckedCount,
    bool DatabaseConnected, IReadOnlyList<AdminRecentCustomer> RecentCustomers,
    IReadOnlyList<AdminRecentDomain> RecentDomains, IReadOnlyList<AdminRecentMailbox> RecentMailboxes,
    SampleMvcApp.Services.StalwartHealthResult MailServer);
public sealed record AdminRecentCustomer(string DisplayName, string Email, DateTimeOffset CreatedAt);
public sealed record AdminRecentDomain(string Name, string CustomerEmail, string Status, string DnsStatus, DateTimeOffset CreatedAt);
public sealed record AdminRecentMailbox(string Address, string CustomerEmail, string Status, DateTimeOffset CreatedAt);
public sealed record AdminCustomerRow(Guid Id, string DisplayName, string Email, DateTimeOffset CreatedAt, int DomainCount, int MailboxCount);
public sealed record AdminDomainRow(Guid Id, string Name, string Status, string CustomerEmail, int MailboxCount, DateTimeOffset CreatedAt);
public sealed record AdminMailboxRow(Guid Id, string Address, string Status, string CustomerEmail, long QuotaBytes, long UsedBytes, DateTimeOffset CreatedAt);\npublic sealed record AdminMailServerViewModel(SampleMvcApp.Services.StalwartHealthResult Health, bool ProvisioningEnabled, bool BaseUrlConfigured);
