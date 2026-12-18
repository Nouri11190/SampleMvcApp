using System.Security.Claims;
using Auth0.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SampleMvcApp.Data;
using SampleMvcApp.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllersWithViews();

var domain = builder.Configuration["AUTH0_DOMAIN"];
var clientId = builder.Configuration["AUTH0_CLIENT_ID"];
var clientSecret = builder.Configuration["AUTH0_CLIENT_SECRET"];
var authConfigured = !string.IsNullOrWhiteSpace(domain) && !string.IsNullOrWhiteSpace(clientId) && !string.IsNullOrWhiteSpace(clientSecret);
if (authConfigured)
{
    builder.Services.AddAuth0WebAppAuthentication(options =>
    {
        options.Domain = domain!;
        options.ClientId = clientId!;
        options.ClientSecret = clientSecret!;
    });
}
else
{
    builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
        .AddCookie(options => options.LoginPath = "/account/auth-not-configured");
}

var connectionString = DatabaseConnection.FromConfiguration(builder.Configuration);
if (!string.IsNullOrWhiteSpace(connectionString))
{
    builder.Services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));
    builder.Services.AddScoped<PortalService>();
}

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("OwnerOnly", policy => policy
        .RequireAuthenticatedUser()
        .RequireAssertion(context =>
        {
            var ownerSubject = builder.Configuration["ADMIN_AUTH0_SUBJECT"];
            var subject = context.User.FindFirst("sub")?.Value
                ?? context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            return !string.IsNullOrWhiteSpace(ownerSubject)
                && string.Equals(subject, ownerSubject, StringComparison.Ordinal);
        }));
});

var app = builder.Build();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}
app.UseForwardedHeaders();
app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.MapGet("/health", () => Results.Json(new { status = "ok", app = "SampleMvcApp" }));

app.MapGet("/ready", async (IServiceProvider services, ILogger<Program> logger) =>
{
    await using var scope = services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetService<AppDbContext>();
    if (db is null)
        return Results.Json(new { status = "not_ready", database = "not_configured" },
            statusCode: StatusCodes.Status503ServiceUnavailable);

    try
    {
        var canConnect = await db.Database.CanConnectAsync();
        return canConnect
            ? Results.Json(new { status = "ready", database = "connected" })
            : Results.Json(new { status = "not_ready", database = "unavailable" },
                statusCode: StatusCodes.Status503ServiceUnavailable);
    }
    catch (Exception ex) when (ex is Npgsql.NpgsqlException or InvalidOperationException or TimeoutException)
    {
        logger.LogError(ex, "Database readiness check failed.");
        return Results.Json(new { status = "not_ready", database = "unavailable" },
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});
app.MapControllerRoute(name: "default", pattern: "{controller=Home}/{action=Index}/{id?}");
app.Run();
