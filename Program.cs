using Auth0.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using SampleMvcApp.Data;
using SampleMvcApp.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();

var domain = builder.Configuration["AUTH0_DOMAIN"];
var clientId = builder.Configuration["AUTH0_CLIENT_ID"];
var clientSecret = builder.Configuration["AUTH0_CLIENT_SECRET"];
var authConfigured = !string.IsNullOrWhiteSpace(domain)
    && !string.IsNullOrWhiteSpace(clientId)
    && !string.IsNullOrWhiteSpace(clientSecret);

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

builder.Services.AddAuthorization();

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
app.MapControllerRoute(name: "default", pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();