using CourseHub.Shared.Domain;
using CourseHub.Shared.Results;

namespace CourseHub.Enrollment.Domain;

/// <summary>ENR-01: Pending → Confirmed or Cancelled. No other transitions.</summary>
internal enum EnrollmentStatus
{
    Pending,
    Confirmed,
    Cancelled
}

/// <summary>
/// One student's seat in one course. Created and changed only through <see cref="CourseSeats"/>,
/// which guards capacity and the waitlist.
/// </summary>
internal sealed class StudentEnrollment : Entity<Guid>
{
    /// <summary>Required by EF Core.</summary>
    private StudentEnrollment()
    {
    }

    private StudentEnrollment(Guid courseId, Guid studentId, DateTimeOffset now)
        : base(Guid.CreateVersion7())
    {
        CourseId = courseId;
        StudentId = studentId;
        Status = EnrollmentStatus.Pending;
        CreatedAt = now;
    }

    public Guid CourseId { get; private set; }

    /// <summary>A user id from the Users module.</summary>
    public Guid StudentId { get; private set; }

    public EnrollmentStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? ConfirmedAt { get; private set; }

    public DateTimeOffset? CancelledAt { get; private set; }

    /// <summary>Pending or Confirmed: the enrollment holds a seat (ENR-02).</summary>
    public bool IsActive => Status != EnrollmentStatus.Cancelled;

    internal static StudentEnrollment CreatePending(Guid courseId, Guid studentId, DateTimeOffset now) =>
        new(courseId, studentId, now);

    // ENR-01: only Pending → Confirmed.
    internal Result Confirm(DateTimeOffset now)
    {
        if (Status != EnrollmentStatus.Pending)
        {
            return EnrollmentErrors.InvalidTransition(Status, EnrollmentStatus.Confirmed);
        }

        Status = EnrollmentStatus.Confirmed;
        ConfirmedAt = now;
        return Result.Success();
    }

    // ENR-01: Pending or Confirmed → Cancelled.
    internal Result Cancel(DateTimeOffset now)
    {
        if (Status == EnrollmentStatus.Cancelled)
        {
            return EnrollmentErrors.AlreadyCancelled;
        }

        Status = EnrollmentStatus.Cancelled;
        CancelledAt = now;
        return Result.Success();
    }
}
