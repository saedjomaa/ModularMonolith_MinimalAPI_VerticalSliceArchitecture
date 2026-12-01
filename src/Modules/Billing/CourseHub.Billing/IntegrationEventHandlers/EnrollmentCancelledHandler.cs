using CourseHub.Billing.Infrastructure;
using CourseHub.Enrollment.Contracts.Events;
using CourseHub.Shared.Events;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Billing.IntegrationEventHandlers;

/*
 Phase 4B — Enrollment → Billing.
 When an enrollment is cancelled while its invoice is still unpaid, the invoice is cancelled too (BIL-10),
 so the student can't pay for a seat they no longer have.
 This event also arrives after cancellations that Billing itself caused (payment failed/expired, refund):
 then the invoice is no longer Unpaid and nothing changes.
 */
/// <summary>Enrollment → Billing: cancels the unpaid invoice of a cancelled enrollment (BIL-10).</summary>
internal sealed class EnrollmentCancelledHandler(BillingDbContext db, TimeProvider clock)
    : IIntegrationEventHandler<EnrollmentCancelled>
{
    public async Task HandleAsync(EnrollmentCancelled integrationEvent, CancellationToken cancellationToken)
    {
        var invoice = await db.Invoices.FirstOrDefaultAsync(i => i.EnrollmentId == integrationEvent.EnrollmentId, cancellationToken)
            ?? throw new InvalidOperationException(
                // EnrollmentCreated is processed first; if it hasn't created the invoice yet, retry later.
                $"No invoice yet for enrollment {integrationEvent.EnrollmentId}.");

        if (invoice.CancelIfUnpaid(clock.GetUtcNow()))
        {
            await db.SaveChangesAsync(cancellationToken); // a conflict throws, and the inbox retries
        }
    }
}
