using CourseHub.Shared.Domain;

namespace CourseHub.Notifications.Domain;

/// <summary>What a logged message is about. One message of each kind per enrollment.</summary>
internal enum MessageKind
{
    /// <summary>The enrollment was confirmed after payment (NTF-01).</summary>
    EnrollmentConfirmed,

    /// <summary>The enrollment was cancelled: by the student, a failed/expired payment, or a refund (NTF-04).</summary>
    EnrollmentCancelled
}

/*
 One row of the message log (NTF-02): what was sent, to whom, when, for which enrollment, and what it is about.
 It is written only after the (fake) sender succeeded, so the log holds sent messages only.
 (EnrollmentId, Kind) is unique: one confirmation and one cancellation message per enrollment at most,
 which also stops a second message if the same event arrives twice.
 */
/// <summary>A message that was sent to a student, kept in the message log (NTF-02).</summary>
internal sealed class SentMessage : AggregateRoot<Guid>
{
    public const int SubjectMaxLength = 200;
    public const int BodyMaxLength = 4000;

    /// <summary>Required by EF Core.</summary>
    private SentMessage()
    {
    }

    private SentMessage(
        MessageKind kind, Guid recipientId, string recipientEmail, string subject, string body, Guid enrollmentId, DateTimeOffset sentAt)
        : base(Guid.CreateVersion7())
    {
        Kind = kind;
        RecipientId = recipientId;
        RecipientEmail = recipientEmail;
        Subject = subject;
        Body = body;
        EnrollmentId = enrollmentId;
        SentAt = sentAt;
    }

    public MessageKind Kind { get; private set; }

    /// <summary>The student (a user id from the Users module).</summary>
    public Guid RecipientId { get; private set; }

    /// <summary>The address it was sent to, as it was at sending time.</summary>
    public string RecipientEmail { get; private set; } = string.Empty;

    public string Subject { get; private set; } = string.Empty;

    public string Body { get; private set; } = string.Empty;

    /// <summary>The related enrollment (NTF-02).</summary>
    public Guid EnrollmentId { get; private set; }

    public DateTimeOffset SentAt { get; private set; }

    public static SentMessage Record(
        MessageKind kind, Guid recipientId, string recipientEmail, string subject, string body, Guid enrollmentId, DateTimeOffset sentAt) =>
        new(kind, recipientId, recipientEmail, Truncate(subject, SubjectMaxLength), Truncate(body, BodyMaxLength), enrollmentId, sentAt);

    private static string Truncate(string value, int maxLength) => value.Length <= maxLength ? value : value[..maxLength];
}
