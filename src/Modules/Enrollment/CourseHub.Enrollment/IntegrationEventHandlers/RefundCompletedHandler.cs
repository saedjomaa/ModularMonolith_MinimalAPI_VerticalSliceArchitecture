using CourseHub.Billing.Contracts.Events;
using CourseHub.Enrollment.Domain;
using CourseHub.Enrollment.Infrastructure;
using CourseHub.Shared.Events;
using CourseHub.Shared.Results;

namespace CourseHub.Enrollment.IntegrationEventHandlers;

/*
 Phase 4B — Billing → Enrollment.
 The payment was refunded: the enrollment is cancelled, and its seat goes to the first student
 on the waitlist (BIL-09, ENR-04). That student then gets their own invoice (EnrollmentCreated → Billing).
 */
/// <summary>Billing → Enrollment: a refund cancels the enrollment; the seat goes to the waitlist (BIL-09).</summary>
internal sealed class RefundCompletedHandler(SeatsWriter writer, TimeProvider clock)
    : IIntegrationEventHandler<RefundCompleted>
{
    public async Task HandleAsync(RefundCompleted integrationEvent, CancellationToken cancellationToken)
    {
        var result = await writer.ExecuteAsync<bool>(integrationEvent.CourseId, CancelRefundedEnrollment, cancellationToken);
        if (result.IsFailure)
        {
            throw new InvalidOperationException(
                $"Could not cancel enrollment {integrationEvent.EnrollmentId}: {result.Error.Description}");
        }

        // The change SeatsWriter applies (again on every retry).
        Task<Result<bool>> CancelRefundedEnrollment(CourseSeats? seats)
        {
            // false = already cancelled (by the student, or the same event handled twice): nothing to do.
            var cancelled = seats?.CancelRefunded(integrationEvent.EnrollmentId, clock.GetUtcNow()) ?? false;
            return Task.FromResult(Result.Success(cancelled));
        }
    }
}
