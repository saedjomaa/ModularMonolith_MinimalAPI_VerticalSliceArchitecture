using CourseHub.Billing.Contracts.Events;
using CourseHub.Enrollment.Domain;
using CourseHub.Enrollment.Infrastructure;
using CourseHub.Shared.Events;
using CourseHub.Shared.Results;
using Microsoft.Extensions.Logging;

namespace CourseHub.Enrollment.IntegrationEventHandlers;

/*
 Phase 4B — Billing → Enrollment.
 The invoice was paid, so the Pending enrollment becomes Confirmed (BIL-06).
 Confirming raises EnrollmentConfirmed, which Notifications will use in Phase 5.
 */
/// <summary>Billing → Enrollment: a successful payment confirms the enrollment (BIL-06).</summary>
internal sealed class PaymentSucceededHandler(SeatsWriter writer, TimeProvider clock, ILogger<PaymentSucceededHandler> logger)
    : IIntegrationEventHandler<PaymentSucceeded>
{
    public async Task HandleAsync(PaymentSucceeded integrationEvent, CancellationToken cancellationToken)
    {
        var result = await writer.ExecuteAsync<bool>(integrationEvent.CourseId, ConfirmEnrollment, cancellationToken);
        if (result.IsSuccess)
        {
            return;
        }

        if (result.Error.Code == EnrollmentErrors.EnrollmentNotFound.Code)
        {
            // The enrollment was cancelled before the payment arrived. Retrying can't fix that,
            // so it is logged; a real system would refund the payment here.
            logger.LogWarning("Payment {InvoiceId} succeeded for enrollment {EnrollmentId}, which is no longer active",
                integrationEvent.InvoiceId, integrationEvent.EnrollmentId);
            return;
        }

        throw new InvalidOperationException(
            $"Could not confirm enrollment {integrationEvent.EnrollmentId}: {result.Error.Description}");

        // The change SeatsWriter applies (again on every retry).
        Task<Result<bool>> ConfirmEnrollment(CourseSeats? seats)
        {
            var confirmed = seats is null
                ? Result.Failure(EnrollmentErrors.EnrollmentNotFound)
                : seats.Confirm(integrationEvent.EnrollmentId, clock.GetUtcNow());

            return Task.FromResult(confirmed.IsSuccess ? Result.Success(true) : Result.Failure<bool>(confirmed.Error));
        }
    }
}
