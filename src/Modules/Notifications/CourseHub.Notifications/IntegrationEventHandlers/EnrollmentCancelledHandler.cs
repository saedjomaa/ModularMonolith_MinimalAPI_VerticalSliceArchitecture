using CourseHub.Enrollment.Contracts.Events;
using CourseHub.Notifications.Domain;
using CourseHub.Notifications.Infrastructure.Sending;
using CourseHub.Shared.Events;

namespace CourseHub.Notifications.IntegrationEventHandlers;

/*
 Enrollment → Notifications.
 An enrollment was cancelled: tell the student, with the reason the event carries (NTF-04):
 - StudentCancelled → "your cancellation is done"
 - Refunded         → "your refund is complete" (one message for the refund; no separate RefundCompleted handler)
 - PaymentFailed    → "cancelled because the payment was declined"
 - PaymentExpired   → "cancelled because the payment time ran out"
 Billing also handles this event (to cancel an unpaid invoice); each module runs only its own handler.
 */
/// <summary>Enrollment → Notifications: messages the student when their enrollment is cancelled, with the reason (NTF-04).</summary>
internal sealed class EnrollmentCancelledHandler(StudentMessenger messenger) : IIntegrationEventHandler<EnrollmentCancelled>
{
    public async Task HandleAsync(EnrollmentCancelled integrationEvent, CancellationToken cancellationToken)
    {
        if (await messenger.AlreadySentAsync(integrationEvent.EnrollmentId, MessageKind.EnrollmentCancelled, cancellationToken))
        {
            return; // the same event handled twice
        }

        var recipient = await messenger.FindRecipientAsync(integrationEvent.StudentId, integrationEvent.CourseId, cancellationToken);
        var (subject, reasonText) = Describe(integrationEvent.Reason, recipient.CourseTitle);

        var body =
            $"Hello {recipient.FullName},\n\n" +
            $"{reasonText}\n\n" +
            "CourseHub";

        await messenger.SendAndLogAsync(
            MessageKind.EnrollmentCancelled, recipient, integrationEvent.EnrollmentId, subject, body, cancellationToken);
    }

    private static (string Subject, string Text) Describe(string? reason, string courseTitle) => reason switch
    {
        CancellationReasons.Refunded => (
            $"Your refund for \"{courseTitle}\" is complete",
            $"Your refund was completed successfully, and your enrollment in \"{courseTitle}\" is cancelled."),
        CancellationReasons.PaymentFailed => (
            $"Your enrollment in \"{courseTitle}\" was cancelled",
            $"Your payment was declined, so your enrollment in \"{courseTitle}\" was cancelled. You can enroll again."),
        CancellationReasons.PaymentExpired => (
            $"Your enrollment in \"{courseTitle}\" was cancelled",
            $"The time to pay ran out, so your enrollment in \"{courseTitle}\" was cancelled. You can enroll again."),
        _ => ( // StudentCancelled, or an older event without a reason
            $"Your enrollment in \"{courseTitle}\" is cancelled",
            $"Your enrollment in \"{courseTitle}\" was cancelled successfully.")
    };
}
