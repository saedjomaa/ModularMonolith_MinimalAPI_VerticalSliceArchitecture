using CourseHub.Shared.Domain;

namespace CourseHub.Enrollment.Domain;

/// <summary>
/// A student waiting for a seat (ENR-03). Order is first-in, first-out by <see cref="JoinedAt"/>,
/// then by the time-ordered id (Guid v7) for entries in the same instant.
/// </summary>
internal sealed class WaitlistEntry : Entity<Guid>
{
    /// <summary>Required by EF Core.</summary>
    private WaitlistEntry()
    {
    }

    private WaitlistEntry(Guid courseId, Guid studentId, DateTimeOffset now)
        : base(Guid.CreateVersion7())
    {
        CourseId = courseId;
        StudentId = studentId;
        JoinedAt = now;
    }

    public Guid CourseId { get; private set; }

    public Guid StudentId { get; private set; }

    public DateTimeOffset JoinedAt { get; private set; }

    internal static WaitlistEntry Create(Guid courseId, Guid studentId, DateTimeOffset now) => new(courseId, studentId, now);
}
