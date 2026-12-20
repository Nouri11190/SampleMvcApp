using Microsoft.EntityFrameworkCore;
using SampleMvcApp.Data;

namespace SampleMvcApp.Services;

/// <summary>
/// Refreshes the parent-delegation proof timestamp. A failed or unavailable
/// parent lookup clears prior proof so stale delegation cannot keep zones live.
/// </summary>
public sealed class NameserverDelegationReconciliationService(
    IServiceScopeFactory scopeFactory,
    NameserverDelegationVerifier verifier,
    ILogger<NameserverDelegationReconciliationService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await ReconcileAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "Nameserver delegation reconciliation failed."); }

            try { await Task.Delay(Interval, stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }

    private async Task ReconcileAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var domains = await db.HostedDomains
            .Where(x => x.OwnershipVerifiedAt != null)
            .ToListAsync(cancellationToken);

        foreach (var domain in domains)
        {
            var verified = await verifier.VerifyAsync(domain.Name, cancellationToken);
            var wasVerified = domain.NameserverDelegationVerifiedAt != null;
            if (verified)
            {
                // Refresh proof on every successful parent query; never keep an old proof indefinitely.
                domain.NameserverDelegationVerifiedAt = DateTimeOffset.UtcNow;
            }
            else
            {
                domain.NameserverDelegationVerifiedAt = null;
            }

            if (wasVerified != verified)
                logger.LogInformation(
                    "Parent nameserver delegation for {Domain} changed to {DelegationStatus}.",
                    domain.Name, verified ? "verified" : "unverified");
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
