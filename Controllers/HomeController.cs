using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SampleMvcApp.Data;
using SampleMvcApp.Services;

namespace SampleMvcApp.Controllers;

public class HomeController(IServiceProvider services, ILogger<HomeController> logger) : Controller
{
    public IActionResult Index() => View();

    [HttpGet("/status")]
    public async Task<IActionResult> Status(CancellationToken cancellationToken)
    {
        var databaseConnected = false;
        int? pendingMigrations = null;
        var db = services.GetService<AppDbContext>();
        if (db is not null)
        {
            try
            {
                databaseConnected = await db.Database.CanConnectAsync(cancellationToken);
                if (databaseConnected)
                    pendingMigrations = (await db.Database.GetPendingMigrationsAsync(cancellationToken)).Count();
            }
            catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException or TimeoutException)
            {
                logger.LogWarning(ex, "Public status page could not complete the database check.");
            }
        }

        var mailService = services.GetService<StalwartHealthService>();
        var mail = mailService is null
            ? new StalwartHealthResult("not_configured", false, false, null, "Mail service health is not available.")
            : await mailService.CheckAsync(cancellationToken);

        return View(new PublicStatusViewModel(
            databaseConnected,
            pendingMigrations,
            mail.Status,
            mail.Message,
            mail.EndpointConfigured));
    }

    public IActionResult Error() => View();
}

public sealed record PublicStatusViewModel(
    bool DatabaseConnected,
    int? PendingMigrationCount,
    string MailServerStatus,
    string MailServerMessage,
    bool MailEndpointConfigured);
