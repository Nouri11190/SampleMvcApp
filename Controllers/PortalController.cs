using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SampleMvcApp.Models;
using SampleMvcApp.Services;

namespace SampleMvcApp.Controllers;

[Authorize]
[Route("portal")]
public sealed class PortalController(IConfiguration configuration, IServiceProvider services,
    DomainDnsVerifier dnsVerifier, ILogger<PortalController> logger) : Controller
{
    private PortalService? Portal => services.GetService<PortalService>();

    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        if (!DatabaseReady()) return DatabaseUnavailable();
        try { return View(await Portal!.GetDashboardAsync(User)); }
        catch (NpgsqlException ex) { logger.LogError(ex, "Customer portal database request failed."); return DatabaseUnavailable(); }
    }

    [HttpGet("profile")]
    public async Task<IActionResult> Profile()
    {
        if (!DatabaseReady()) return DatabaseUnavailable();
        try { return View(await Portal!.GetProfileAsync(User)); }
        catch (NpgsqlException ex) { logger.LogError(ex, "Customer profile database request failed."); return DatabaseUnavailable(); }
    }

    [HttpPost("profile")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Profile(CustomerProfileInput input)
    {
        if (!DatabaseReady()) return DatabaseUnavailable();
        if (!ModelState.IsValid) return View(input);
        try { await Portal!.UpdateProfileAsync(User, input); TempData["Notice"] = "Your contact profile has been saved."; return RedirectToAction(nameof(Profile)); }
        catch (Exception ex) when (ex is NpgsqlException or DbUpdateException)
        {
            logger.LogError(ex, "Customer profile update failed.");
            ModelState.AddModelError(string.Empty, "We could not save your profile. Please try again.");
            return View(input);
        }
    }

    [HttpGet("domains")]
    public async Task<IActionResult> Domains()
    {
        if (!DatabaseReady()) return DatabaseUnavailable();
        try { return View(await Portal!.GetDomainsAsync(User)); }
        catch (NpgsqlException ex) { logger.LogError(ex, "Domain list database request failed."); return DatabaseUnavailable(); }
    }

    [HttpPost("domains")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddDomain(string domain)
    {
        if (!DatabaseReady()) return DatabaseUnavailable();
        try { await Portal!.AddDomainAsync(User, domain); TempData["Notice"] = "Domain added. Configure the DNS records shown by your mail provider when that integration is available."; }
        catch (InvalidOperationException ex) { TempData["DomainError"] = ex.Message; }
        catch (DbUpdateException ex) { logger.LogError(ex, "Domain creation failed."); TempData["DomainError"] = "The domain could not be saved. Check that it is not already registered."; }
        catch (NpgsqlException ex) { logger.LogError(ex, "Domain creation failed."); TempData["DomainError"] = "The database request failed. Try again later."; }
        return RedirectToAction(nameof(Domains));
    }

    [HttpPost("domains/{domainId:guid}/verify-dns")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> VerifyDomainDns(Guid domainId)
    {
        if (!DatabaseReady()) return DatabaseUnavailable();
        try
        {
            var domain = (await Portal!.GetDomainsAsync(User)).SingleOrDefault(x => x.Id == domainId);
            if (domain is null)
            {
                TempData["Error"] = "The selected domain was not found in your account.";
                return RedirectToAction(nameof(Domains));
            }

            var result = await dnsVerifier.VerifyAsync(domain.Name, HttpContext.RequestAborted);
            await Portal.UpdateDomainDnsStatusAsync(User, domainId,
                result.IsVerified ? DnsVerificationStatus.Verified : DnsVerificationStatus.Failed);

            TempData[result.IsVerified ? "Notice" : "Error"] = result.IsVerified
                ? $"DNS check passed: {domain.Name} resolves to Render's expected IPv4 address {result.ExpectedIpv4Address}. This confirms the A-record target only, not domain ownership or email delivery."
                : $"DNS check did not find Render's expected IPv4 address {result.ExpectedIpv4Address} for {domain.Name}. Current IPv4 answers: {(result.ResolvedIpv4Addresses.Count == 0 ? "none" : string.Join(", ", result.ResolvedIpv4Addresses))}. Check the DNS records and retry.";
        }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        catch (Exception ex) when (ex is NpgsqlException or DbUpdateException)
        {
            logger.LogError(ex, "Domain DNS verification state could not be saved.");
            TempData["Error"] = "The DNS result could not be saved. Please try again.";
        }
        return RedirectToAction(nameof(Domains));
    }

    [HttpGet("mailboxes")]
    public async Task<IActionResult> Mailboxes()
    {
        if (!DatabaseReady()) return DatabaseUnavailable();
        try { return View(await Portal!.GetDomainsAsync(User)); }
        catch (NpgsqlException ex) { logger.LogError(ex, "Mailbox list database request failed."); return DatabaseUnavailable(); }
    }

    [HttpPost("mailboxes")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddMailbox(Guid domainId, string localPart)
    {
        if (!DatabaseReady()) return DatabaseUnavailable();
        try { await Portal!.AddMailboxAsync(User, domainId, localPart); TempData["Notice"] = "Mailbox record created. Mail-server provisioning is not yet connected."; }
        catch (InvalidOperationException ex) { TempData["MailboxError"] = ex.Message; }
        catch (DbUpdateException ex) { logger.LogError(ex, "Mailbox creation failed."); TempData["MailboxError"] = "The mailbox could not be saved. Check whether it already exists."; }
        catch (NpgsqlException ex) { logger.LogError(ex, "Mailbox creation failed."); TempData["MailboxError"] = "The database request failed. Try again later."; }
        return RedirectToAction(nameof(Mailboxes));
    }

    [HttpPost("mailboxes/{mailboxId:guid}/delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteMailbox(Guid mailboxId)
    {
        if (!DatabaseReady()) return DatabaseUnavailable();
        try { await Portal!.DeleteMailboxAsync(User, mailboxId); TempData["Notice"] = "Mailbox record deleted."; }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        catch (Exception ex) when (ex is NpgsqlException or DbUpdateException)
        { logger.LogError(ex, "Mailbox deletion failed."); TempData["Error"] = "The mailbox could not be deleted. Please try again."; }
        return RedirectToAction(nameof(Mailboxes));
    }

    private bool DatabaseReady() => !string.IsNullOrWhiteSpace(configuration["DATABASE_URL"]) ||
        !string.IsNullOrWhiteSpace(configuration.GetConnectionString("DefaultConnection"));

    private IActionResult DatabaseUnavailable()
    {
        Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        return View("DatabaseUnavailable");
    }
}