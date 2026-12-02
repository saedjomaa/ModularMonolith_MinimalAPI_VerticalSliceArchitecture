using CourseHub.Enrollment.Contracts.Events;
using CourseHub.Notifications.Domain;
using CourseHub.Notifications.Infrastructure.Sending;
using CourseHub.Shared.Events;

namespace CourseHub.Notifications.IntegrationEventHandlers;

/*
 Enrollment → Notifications.
 An enrollment became Confirmed (after a successful payment): send the student a message (NTF-01).
 StudentMessenger finds the email and the course title, sends through the fake sender and logs the message.
 */
/// <summary>Enrollment → Notifications: messages the student when their enrollment is confirmed (NTF-01).</summary>
internal sealed class EnrollmentConfirmedHandler(StudentMessenger messenger) : IIntegrationEventHandler<EnrollmentConfirmed>
{
    public async Task HandleAsync(EnrollmentConfirmed integrationEvent, CancellationToken cancellationToken)
    {
        if (await messenger.AlreadySentAsync(integrationEvent.EnrollmentId, MessageKind.EnrollmentConfirmed, cancellationToken))
        {
            return; // the same event handled twice
        }

        var recipient = await messenger.FindRecipientAsync(integrationEvent.StudentId, integrationEvent.CourseId, cancellationToken);

        var subject = $"Your enrollment in \"{recipient.CourseTitle}\" is confirmed";
        var body =
            $"Hello {recipient.FullName},\n\n" +
            $"Your payment was received and your seat in \"{recipient.CourseTitle}\" is confirmed.\n\n" +
            "CourseHub";

        await messenger.SendAndLogAsync(
            MessageKind.EnrollmentConfirmed, recipient, integrationEvent.EnrollmentId, subject, body, cancellationToken);
    }
}
