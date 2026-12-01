using CourseHub.Billing.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CourseHub.Billing.Infrastructure;

/*
 Runs in the background (every Billing:ExpiryCheckInterval):
 finds unpaid invoices whose due time has passed and expires them (BIL-04).
 Each invoice is saved on its own, so one conflict (e.g. the student paying at the same moment)
 doesn't block the others; that invoice is simply checked again on the next cycle.
 */
/// <summary>Background job that expires unpaid invoices after their payment window (BIL-04).</summary>
internal sealed class PaymentTimeoutWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<BillingOptions> options,
    TimeProvider clock,
    ILogger<PaymentTimeoutWorker> logger) : BackgroundService
{
    private const int BatchSize = 50;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.ExpiryCheckInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await ExpireOverdueInvoicesAsync(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Expiring overdue invoices failed");
            }
        }
    }

    private async Task ExpireOverdueInvoicesAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var now = clock.GetUtcNow();

        var overdue = await db.Invoices
            .Where(i => i.Status == InvoiceStatus.Unpaid && i.DueAt <= now)
            .OrderBy(i => i.DueAt)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);

        foreach (var invoice in overdue)
        {
            if (invoice.Expire(now).IsFailure)
            {
                continue;
            }

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                logger.LogInformation("Invoice {InvoiceId} expired (unpaid after its due time)", invoice.Id);
            }
            catch (DbUpdateConcurrencyException)
            {
                // Changed at the same moment (e.g. just paid). Forget our change; the next cycle re-checks it.
                db.Entry(invoice).State = EntityState.Detached;
            }
        }
    }
}
