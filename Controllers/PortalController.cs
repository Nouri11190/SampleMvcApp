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
    DomainDnsVerifier dnsVerifier, DomainOwnershipVerifier ownershipVerifier, StalwartProvisioningClient stalwart, ILogger<PortalController> logger) : Controller
{
    private PortalService? Portal => services.GetService<PortalService>();
    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        if (!DatabaseReady()) return DatabaseUnavailable();
        try
        {
            var mailServer = HttpContext.RequestServices.GetService<StalwartHealthService>();
            ViewBag.MailServer = mailServer is null
                ? new StalwartHealthResult("not_configured", false, false, null, "Mail service health is not available.")
                : await mailServer.CheckAsync(HttpContext.RequestAborted);
            return View(await Portal!.GetDashboardAsync(User));
        }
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
        { logger.LogError(ex, "Customer profile update failed."); ModelState.AddModelError(string.Empty, "We could not save your profile. Please try again."); return View(input); }
    }
    [HttpGet("domains")]
    public async Task<IActionResult> Domains()
    {
        if (!DatabaseReady()) return DatabaseUnavailable();
        ViewBag.StalwartProvisioningEnabled = stalwart.IsEnabled;
        try { return View(await Portal!.GetDomainsAsync(User)); }
        catch (NpgsqlException ex) { logger.LogError(ex, "Domain list database request failed."); return DatabaseUnavailable(); }
    }
    [HttpPost("domains")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddDomain(string domain)
    {
        if (!DatabaseReady()) return DatabaseUnavailable();
        try { await Portal!.AddDomainAsync(User, domain); TempData["Notice"] = "Domain added. Generate a TXT ownership challenge to prove control before mail setup."; }
        catch (InvalidOperationException ex) { TempData["DomainError"] = ex.Message; }
        catch (DbUpdateException ex) { logger.LogError(ex, "Domain creation failed."); TempData["DomainError"] = "The domain could not be saved. Check that it is not already registered."; }
        catch (NpgsqlException ex) { logger.LogError(ex, "Domain creation failed."); TempData["DomainError"] = "The database request failed. Try again later."; }
        return RedirectToAction(nameof(Domains));
    }
    [HttpPost("domains/{domainId:guid}/provision")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ProvisionDomain(Guid domainId)
    {
        if (!DatabaseReady()) return DatabaseUnavailable();
        try
        {
            var result = await Portal!.ProvisionDomainAsync(User, domainId, HttpContext.RequestAborted);
            TempData[result.Succeeded ? "Notice" : "Error"] = result.Message;
        }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        catch (Exception ex) when (ex is NpgsqlException or DbUpdateException)
        { logger.LogError(ex, "Stalwart domain provisioning state could not be saved."); TempData["Error"] = "The domain provisioning result could not be saved. Please retry."; }
        return RedirectToAction(nameof(Domains));
    }
    [HttpPost("domains/{domainId:guid}/ownership-challenge")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateOwnershipChallenge(Guid domainId)
    {
        if (!DatabaseReady()) return DatabaseUnavailable();
        try
        {
            var challenge = await Portal!.CreateDomainOwnershipChallengeAsync(User, domainId);
            TempData["OwnershipRecordName"] = challenge.RecordName;
            TempData["OwnershipRecordValue"] = challenge.RecordValue;
            TempData["OwnershipExpiresAt"] = challenge.ExpiresAt.ToString("u");
            TempData["Notice"] = "Add the TXT record below at your DNS provider, wait for DNS propagation, then verify ownership.";
        }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        catch (Exception ex) when (ex is NpgsqlException or DbUpdateException)
        { logger.LogError(ex, "Domain ownership challenge could not be saved."); TempData["Error"] = "The ownership challenge could not be saved. Try again."; }
        return RedirectToAction(nameof(Domains));
    }
    [HttpPost("domains/{domainId:guid}/verify-ownership")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> VerifyDomainOwnership(Guid domainId)
    {
        if (!DatabaseReady()) return DatabaseUnavailable();
        try
        {
            var domain = await Portal!.GetDomainForOwnershipVerificationAsync(User, domainId);
            if (string.IsNullOrWhiteSpace(domain.OwnershipChallenge) || domain.OwnershipChallengeExpiresAt is null ||
                domain.OwnershipChallengeExpiresAt <= DateTimeOffset.UtcNow)
            { TempData["Error"] = "No valid ownership challenge exists. Generate a new TXT challenge first."; return RedirectToAction(nameof(Domains)); }
            var challenge = domain.OwnershipChallenge;
            if (!await ownershipVerifier.VerifyAsync(domain.Name, challenge, HttpContext.RequestAborted))
            { TempData["Error"] = $"TXT ownership record was not found for {domain.Name}. Check the exact host and value, allow DNS propagation, and retry."; return RedirectToAction(nameof(Domains)); }
            await Portal.MarkDomainOwnershipVerifiedAsync(User, domainId, challenge);
            TempData["Notice"] = $"Domain ownership verified for {domain.Name}. This does not configure email delivery or activate mailboxes.";
        }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException or NpgsqlException or DbUpdateException)
        { logger.LogError(ex, "Domain ownership DNS verification failed."); TempData["Error"] = "The DNS ownership lookup could not be completed. Please retry shortly."; }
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
            if (domain is null) { TempData["Error"] = "The selected domain was not found in your account."; return RedirectToAction(nameof(Domains)); }
            var result = await dnsVerifier.VerifyAsync(domain.Name, HttpContext.RequestAborted);
            await Portal.UpdateDomainDnsStatusAsync(User, domainId, result.IsVerified ? DnsVerificationStatus.Verified : DnsVerificationStatus.Failed);
            TempData[result.IsVerified ? "Notice" : "Error"] = result.IsVerified
                ? $"DNS A-record check passed: {domain.Name} resolves to the configured expected IPv4 address {result.ExpectedIpv4Address}. This is separate from domain ownership and email delivery."
                : $"DNS check did not find the configured expected IPv4 address {result.ExpectedIpv4Address} for {domain.Name}. Current IPv4 answers: {(result.ResolvedIpv4Addresses.Count == 0 ? "none" : string.Join(", ", result.ResolvedIpv4Addresses))}.";
        }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        catch (Exception ex) when (ex is NpgsqlException or DbUpdateException)
        { logger.LogError(ex, "Domain DNS verification state could not be saved."); TempData["Error"] = "The DNS result could not be saved. Please try again."; }
        return RedirectToAction(nameof(Domains));
    }
    [HttpGet("mailboxes")]
    public async Task<IActionResult> Mailboxes()
    {
        if (!DatabaseReady()) return DatabaseUnavailable();
        ViewBag.StalwartProvisioningEnabled = stalwart.IsEnabled;
        try { return View(await Portal!.GetDomainsAsync(User)); }
        catch (NpgsqlException ex) { logger.LogError(ex, "Mailbox list database request failed."); return DatabaseUnavailable(); }
    }
    [HttpPost("mailboxes")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddMailbox(Guid domainId, string localPart, string? password)
    {
        if (!DatabaseReady()) return DatabaseUnavailable();
        try
        {
            var mailbox = await Portal!.AddMailboxAsync(User, domainId, localPart);
            if (stalwart.IsEnabled && !string.IsNullOrWhiteSpace(password))
            {
                var result = await Portal.ProvisionMailboxAsync(User, mailbox.Id, password, HttpContext.RequestAborted);
                TempData[result.Succeeded ? "Notice" : "Error"] = result.Message;
            }
            else
                TempData["Notice"] = "Mailbox record created. It remains pending until Stalwart confirms provisioning.";
        }
        catch (InvalidOperationException ex) { TempData["MailboxError"] = ex.Message; }
        catch (DbUpdateException ex) { logger.LogError(ex, "Mailbox creation failed."); TempData["MailboxError"] = "The mailbox could not be saved. Check whether it already exists."; }
        catch (NpgsqlException ex) { logger.LogError(ex, "Mailbox creation failed."); TempData["MailboxError"] = "The database request failed. Try again later."; }
        return RedirectToAction(nameof(Mailboxes));
    }
    [HttpPost("mailboxes/{mailboxId:guid}/provision")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ProvisionMailbox(Guid mailboxId, string password)
    {
        if (!DatabaseReady()) return DatabaseUnavailable();
        try
        {
            var result = await Portal!.ProvisionMailboxAsync(User, mailboxId, password, HttpContext.RequestAborted);
            TempData[result.Succeeded ? "Notice" : "Error"] = result.Message;
        }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        catch (Exception ex) when (ex is NpgsqlException or DbUpdateException)
        { logger.LogError(ex, "Mailbox provisioning state could not be saved."); TempData["Error"] = "The mailbox provisioning result could not be saved. Please retry."; }
        return RedirectToAction(nameof(Mailboxes));
    }
    [HttpPost("mailboxes/{mailboxId:guid}/delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteMailbox(Guid mailboxId, CancellationToken cancellationToken)
    {
        if (!DatabaseReady()) return DatabaseUnavailable();
        try { await Portal!.DeleteMailboxAsync(User, mailboxId, cancellationToken); TempData["Notice"] = "Mailbox record deleted. If it was provisioned, Stalwart confirmed remote deletion first."; }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        catch (Exception ex) when (ex is NpgsqlException or DbUpdateException)
        { logger.LogError(ex, "Mailbox deletion failed."); TempData["Error"] = "The mailbox could not be deleted. Please try again."; }
        return RedirectToAction(nameof(Mailboxes));
    }
    private bool DatabaseReady() => !string.IsNullOrWhiteSpace(configuration["DATABASE_URL"]) ||
        !string.IsNullOrWhiteSpace(configuration.GetConnectionString("DefaultConnection"));
    private IActionResult DatabaseUnavailable()
    { Response.StatusCode = StatusCodes.Status503ServiceUnavailable; return View("DatabaseUnavailable"); }
}
