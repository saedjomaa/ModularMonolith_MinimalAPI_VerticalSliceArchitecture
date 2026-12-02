using CourseHub.Billing.Contracts.Events;
using CourseHub.Enrollment.Domain;
using CourseHub.Enrollment.Infrastructure;
using CourseHub.Shared.Events;
using CourseHub.Shared.Results;

namespace CourseHub.Enrollment.IntegrationEventHandlers;

/*
 Phase 4B — Billing → Enrollment.
 The payment failed (BIL-03) or the invoice expired unpaid (BIL-04): the Pending enrollment is cancelled,
 and its seat goes to the first student on the waitlist (BIL-08, ENR-04).
 That student gets a new Pending enrollment, so EnrollmentCreated goes back to Billing, which creates
 their invoice with a fresh 30-minute window (BIL-11).
 One class handles both events, because the rule is the same.
 */
/// <summary>Billing → Enrollment: a failed or expired payment cancels the enrollment; the seat goes to the waitlist (BIL-08).</summary>
internal sealed class PaymentFailedOrExpiredHandler(SeatsWriter writer, TimeProvider clock)
    : IIntegrationEventHandler<PaymentFailed>, IIntegrationEventHandler<PaymentExpired>
{
    public Task HandleAsync(PaymentFailed integrationEvent, CancellationToken cancellationToken) =>
        CancelAsync(integrationEvent.CourseId, integrationEvent.EnrollmentId, CancellationReason.PaymentFailed, cancellationToken);

    public Task HandleAsync(PaymentExpired integrationEvent, CancellationToken cancellationToken) =>
        CancelAsync(integrationEvent.CourseId, integrationEvent.EnrollmentId, CancellationReason.PaymentExpired, cancellationToken);

    // The reason travels on EnrollmentCancelled, so Notifications can tell the student why (NTF-04).
    private async Task CancelAsync(Guid courseId, Guid enrollmentId, CancellationReason reason, CancellationToken cancellationToken)
    {
        var result = await writer.ExecuteAsync<bool>(courseId, CancelUnpaidEnrollment, cancellationToken);
        if (result.IsFailure)
        {
            throw new InvalidOperationException($"Could not cancel enrollment {enrollmentId}: {result.Error.Description}");
        }

        // The change SeatsWriter applies (again on every retry).
        Task<Result<bool>> CancelUnpaidEnrollment(CourseSeats? seats)
        {
            // false = already cancelled (e.g. the same event handled twice): nothing to do.
            var cancelled = seats?.CancelUnpaid(enrollmentId, reason, clock.GetUtcNow()) ?? false;
            return Task.FromResult(Result.Success(cancelled));
        }
    }
}
