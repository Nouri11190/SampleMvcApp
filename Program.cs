using Auth0.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using SampleMvcApp.Data;
using SampleMvcApp.Security;
using SampleMvcApp.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllersWithViews();
builder.Services.AddSingleton<DomainDnsVerifier>();
builder.Services.AddSingleton<IDnsParentDelegationLookup, UdpDnsParentDelegationLookup>();
builder.Services.AddSingleton<NameserverDelegationVerifier>();
builder.Services.AddSingleton<CoreDnsCorefileRenderer>();
builder.Services.AddSingleton<ICoreDnsConfigValidator, CoreDnsProcessValidator>();
builder.Services.AddSingleton<IDnsZonePublisher, FileDnsZonePublisher>();
builder.Services.AddHttpClient<DomainOwnershipVerifier>(client => client.Timeout = TimeSpan.FromSeconds(8));
builder.Services.AddHttpClient<StalwartHealthService>();
builder.Services.AddHttpClient<StalwartProvisioningClient>(client => client.Timeout = TimeSpan.FromSeconds(15));

var domain = builder.Configuration["AUTH0_DOMAIN"];
var clientId = builder.Configuration["AUTH0_CLIENT_ID"];
var clientSecret = builder.Configuration["AUTH0_CLIENT_SECRET"];
var authConfigured = !string.IsNullOrWhiteSpace(domain) && !string.IsNullOrWhiteSpace(clientId) && !string.IsNullOrWhiteSpace(clientSecret);
if (authConfigured)
{
    builder.Services.AddAuth0WebAppAuthentication(options => { options.Domain = domain!; options.ClientId = clientId!; options.ClientSecret = clientSecret!; });
}
else
{
    builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options => options.LoginPath = "/account/auth-not-configured");
}
var connectionString = DatabaseConnection.FromConfiguration(builder.Configuration);
if (!string.IsNullOrWhiteSpace(connectionString))
{
    builder.Services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));
    builder.Services.AddScoped<PortalService>();
    builder.Services.AddHostedService<NameserverDelegationReconciliationService>();
    builder.Services.AddHostedService<DnsZoneReconciliationService>();
}
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("OwnerOnly", policy => policy.RequireAuthenticatedUser()
        .RequireAssertion(context => OwnerAuthorization.IsOwner(context.User, builder.Configuration["ADMIN_AUTH0_SUBJECT"])));
});
var app = builder.Build();
if (app.Configuration.GetValue<bool>("APPLY_DATABASE_MIGRATIONS"))
{
    await using var migrationScope = app.Services.CreateAsyncScope();
    var migrationDb = migrationScope.ServiceProvider.GetService<AppDbContext>()
        ?? throw new InvalidOperationException("APPLY_DATABASE_MIGRATIONS is enabled, but DATABASE_URL is not configured.");
    app.Logger.LogInformation("Applying explicitly requested database migrations.");
    await migrationDb.Database.MigrateAsync();
    app.Logger.LogInformation("Requested database migrations completed.");
}
if (!app.Environment.IsDevelopment()) { app.UseExceptionHandler("/Home/Error"); app.UseHsts(); }
app.UseForwardedHeaders(); app.UseHttpsRedirection(); app.UseStaticFiles(); app.UseRouting(); app.UseAuthentication(); app.UseAuthorization();
app.MapGet("/health", () => Results.Json(new { status = "ok", app = "SampleMvcApp" }));
app.MapGet("/admin/mail-server/status", async (StalwartHealthService mailServer, CancellationToken cancellationToken) =>
    Results.Json(await mailServer.CheckAsync(cancellationToken))).RequireAuthorization("OwnerOnly");
app.MapGet("/ready", async (IServiceProvider services, ILogger<Program> logger) =>
{
    await using var scope = services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetService<AppDbContext>();
    if (db is null) return Results.Json(new { status = "not_ready", database = "not_configured" }, statusCode: StatusCodes.Status503ServiceUnavailable);
    try
    {
        var canConnect = await db.Database.CanConnectAsync();
        if (!canConnect) return Results.Json(new { status = "not_ready", database = "unavailable", migrations = "unknown" }, statusCode: StatusCodes.Status503ServiceUnavailable);
        var pendingMigrations = (await db.Database.GetPendingMigrationsAsync()).Count();
        return pendingMigrations == 0
            ? Results.Json(new { status = "ready", database = "connected", migrations = "current", pendingMigrationCount = 0 })
            : Results.Json(new { status = "not_ready", database = "connected", migrations = "pending", pendingMigrationCount = pendingMigrations }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }
    catch (Exception ex) when (ex is Npgsql.NpgsqlException or InvalidOperationException or TimeoutException)
    { logger.LogError(ex, "Database readiness check failed."); return Results.Json(new { status = "not_ready", database = "unavailable" }, statusCode: StatusCodes.Status503ServiceUnavailable); }
});
app.MapControllerRoute(name: "default", pattern: "{controller=Home}/{action=Index}/{id?}");
app.Run();
public partial class Program { }
