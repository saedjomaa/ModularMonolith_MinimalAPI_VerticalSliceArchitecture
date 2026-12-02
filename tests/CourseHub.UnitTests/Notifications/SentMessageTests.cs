using CourseHub.Enrollment.Contracts.Events;
using CourseHub.Notifications.Domain;
using CourseHub.Notifications.Infrastructure.Sending;
using Microsoft.Extensions.Logging.Abstractions;

namespace CourseHub.UnitTests.Notifications;

public sealed class SentMessageTests
{
    [Fact]
    public void Record_KeepsEverythingTheLogNeeds() // NTF-02
    {
        var recipient = Guid.NewGuid();
        var enrollment = Guid.NewGuid();

        var message = SentMessage.Record(MessageKind.EnrollmentConfirmed, recipient, "sara@example.com", "Confirmed", "Hello", enrollment, TestClock.Now);

        message.Kind.ShouldBe(MessageKind.EnrollmentConfirmed);
        message.RecipientId.ShouldBe(recipient);
        message.RecipientEmail.ShouldBe("sara@example.com");
        message.Subject.ShouldBe("Confirmed");
        message.Body.ShouldBe("Hello");
        message.EnrollmentId.ShouldBe(enrollment);
        message.SentAt.ShouldBe(TestClock.Now);
    }

    [Fact]
    public void Record_TooLongText_IsTruncatedToColumnSize() // NTF-02
    {
        var message = SentMessage.Record(MessageKind.EnrollmentCancelled, Guid.NewGuid(), "a@b.c",
            new string('s', SentMessage.SubjectMaxLength + 50), new string('b', SentMessage.BodyMaxLength + 50), Guid.NewGuid(), TestClock.Now);

        message.Subject.Length.ShouldBe(SentMessage.SubjectMaxLength);
        message.Body.Length.ShouldBe(SentMessage.BodyMaxLength);
    }

    [Fact]
    public async Task FakeSender_Send_CompletesWithoutRealEmail() // NTF-03
    {
        var sender = new FakeMessageSender(NullLogger<FakeMessageSender>.Instance);

        await Should.NotThrowAsync(() => sender.SendAsync("sara@example.com", "Subject", "Body", CancellationToken.None));
    }

    [Fact]
    public void CancellationReasons_MatchTheEnrollmentEnum() // NTF-04: the contract strings come from the domain enum names
    {
        string[] contract =
        [
            CancellationReasons.StudentCancelled, CancellationReasons.PaymentFailed,
            CancellationReasons.PaymentExpired, CancellationReasons.Refunded
        ];

        contract.ShouldBe(Enum.GetNames<CourseHub.Enrollment.Domain.CancellationReason>(), ignoreOrder: true);
    }
}
