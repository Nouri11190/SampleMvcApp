using System.Security.Claims;
using Auth0.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;

namespace SampleMvcApp.Controllers;

public class AccountController : Controller
{
    private readonly bool _authConfigured;

    public AccountController(IConfiguration configuration)
    {
        _authConfigured =
            !string.IsNullOrWhiteSpace(configuration["AUTH0_DOMAIN"]) &&
            !string.IsNullOrWhiteSpace(configuration["AUTH0_CLIENT_ID"]) &&
            !string.IsNullOrWhiteSpace(configuration["AUTH0_CLIENT_SECRET"]);
    }
    [HttpGet]
    public IActionResult Login(string? returnUrl = "/")
    {
        if (!_authConfigured) return RedirectToAction(nameof(AuthNotConfigured));
        if (!Url.IsLocalUrl(returnUrl)) returnUrl = "/";
        return Challenge(new AuthenticationProperties { RedirectUri = returnUrl },
            Auth0Constants.AuthenticationScheme);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        if (_authConfigured)
        {
            await HttpContext.SignOutAsync(Auth0Constants.AuthenticationScheme,
                new AuthenticationProperties { RedirectUri = Url.Action("Index", "Home") });
        }
        await HttpContext.SignOutAsync("Cookies");
        return RedirectToAction("Index", "Home");
    }

    [HttpGet]
    public IActionResult AuthNotConfigured() => StatusCode(503, View());

    [HttpGet]
    public IActionResult Profile()
    {
        if (!(User.Identity?.IsAuthenticated ?? false)) return RedirectToAction(nameof(Login));
        string? Claim(string type) => User.FindFirst(type)?.Value;
        return View(new UserProfileViewModel(Claim("name") ?? User.Identity?.Name ?? "User",
            Claim("email") ?? "", Claim("picture"), Claim("email_verified") ?? "",
            Claim(ClaimTypes.NameIdentifier) ?? Claim("sub") ?? ""));
    }

    [HttpGet]
    public IActionResult Claims()
    {
        if (!(User.Identity?.IsAuthenticated ?? false)) return RedirectToAction(nameof(Login));
        var allowed = new[] { "name", "email", "email_verified", "sub", "nickname" };
        return View(User.Claims.Where(c => allowed.Contains(c.Type))
            .Select(c => new ClaimViewModel(c.Type, c.Value)).ToList());
    }

    [HttpGet]
    public IActionResult AccessDenied() => StatusCode(403, View());
}

public record UserProfileViewModel(string Name, string Email, string? PictureUrl,
    string EmailVerified, string Subject);
public record ClaimViewModel(string Type, string Value);
