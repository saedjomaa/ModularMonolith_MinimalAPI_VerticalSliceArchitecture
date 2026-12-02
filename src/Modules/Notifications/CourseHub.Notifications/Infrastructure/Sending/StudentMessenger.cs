using CourseHub.Courses.Contracts;
using CourseHub.Notifications.Domain;
using CourseHub.Users.Contracts;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace CourseHub.Notifications.Infrastructure.Sending;

/// <summary>Who receives a message, and the course it is about.</summary>
internal sealed record Recipient(Guid StudentId, string Email, string FullName, string CourseTitle);

/*
 The steps every Notifications handler repeats, so each handler only decides the text:
 1) AlreadySentAsync  → idempotency: the inbox may run the same event twice.
 2) FindRecipientAsync → asks Users (email, name) and Courses (title); queries, not events.
 3) SendAndLogAsync   → sends through the fake sender (NTF-03), then stores it in the message log (NTF-02).
 */
/// <summary>Sends a message to a student about one enrollment, once, and logs it.</summary>
internal sealed class StudentMessenger(
    NotificationsDbContext db,
    IUsersApi users,
    ICoursesApi courses,
    IMessageSender sender,
    TimeProvider clock)
{
    public Task<bool> AlreadySentAsync(Guid enrollmentId, MessageKind kind, CancellationToken cancellationToken) =>
        db.MessageLog.AnyAsync(m => m.EnrollmentId == enrollmentId && m.Kind == kind, cancellationToken);

    public async Task<Recipient> FindRecipientAsync(Guid studentId, Guid courseId, CancellationToken cancellationToken)
    {
        var student = await users.GetUserAsync(studentId, cancellationToken)
            ?? throw new InvalidOperationException($"Student {studentId} was not found."); // the inbox retries

        var course = await courses.GetCourseAsync(courseId, cancellationToken);
        return new Recipient(student.Id, student.Email, student.FullName, course?.Title ?? "your course");
    }

    public async Task SendAndLogAsync(
        MessageKind kind, Recipient recipient, Guid enrollmentId, string subject, string body, CancellationToken cancellationToken)
    {
        await sender.SendAsync(recipient.Email, subject, body, cancellationToken); // NTF-03

        db.MessageLog.Add(SentMessage.Record(
            kind, recipient.StudentId, recipient.Email, subject, body, enrollmentId, clock.GetUtcNow())); // NTF-02

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            // Unique (EnrollmentId, Kind): a parallel run already logged it.
        }
    }
}
