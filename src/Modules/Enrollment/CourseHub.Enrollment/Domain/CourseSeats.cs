using CourseHub.Shared.Domain;
using CourseHub.Shared.Results;

namespace CourseHub.Enrollment.Domain;

/*
 CourseSeats is the aggregate that guards one course's seats. Every change to the enrollments or the waitlist goes through it:
 - ENR-02: taken seats (Pending + Confirmed) never exceed the capacity.
 - ENR-03: when the course is full, the student joins the waitlist (first in, first out).
 - ENR-04: on a cancellation or a capacity increase, the first waitlisted student takes the seat automatically.
 - ENR-05: a student can't hold two active enrollments or two waitlist places for the same course.
 Every change updates the CourseSeats row itself (SeatsTaken and UpdatedAt), so RowVersion detects any two concurrent requests.
 */
/// <summary>
/// Seats of one course (Id = course id): active enrollments, the waitlist and the capacity.
/// Enforces ENR-01 … ENR-05. Every change updates this row, so its RowVersion detects concurrent writes (ENR-02).
/// </summary>
internal sealed class CourseSeats : AggregateRoot<Guid>
{
    private readonly List<StudentEnrollment> _enrollments = [];
    private readonly List<WaitlistEntry> _waitlist = [];

    /// <summary>Required by EF Core.</summary>
    private CourseSeats()
    {
    }

    private CourseSeats(Guid courseId, int capacity, DateTimeOffset now)
        : base(courseId)
    {
        Capacity = capacity;
        UpdatedAt = now;
    }

    public Guid CourseId => Id;

    public int Capacity { get; private set; }

    /// <summary>Number of active (Pending + Confirmed) enrollments.</summary>
    public int SeatsTaken { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Incremented on every change, so the row is always updated (and RowVersion checked).</summary>
    public long Version { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    /// <summary>Loaded enrollments. Repositories load only active ones.</summary>
    public IReadOnlyCollection<StudentEnrollment> Enrollments => _enrollments.AsReadOnly();

    /// <summary>The waitlist in first-in, first-out order.</summary>
    public IReadOnlyList<WaitlistEntry> Waitlist =>
        [.. _waitlist.OrderBy(w => w.JoinedAt).ThenBy(w => w.Id)];

    public bool HasFreeSeat => SeatsTaken < Capacity;

    public static CourseSeats Create(Guid courseId, int capacity, DateTimeOffset now) => new(courseId, capacity, now);

    /// <summary>Enrolls the student, or puts them on the waitlist when the course is full.</summary>
    public Result<EnrollOutcome> Enroll(Guid studentId, DateTimeOffset now)
    {
        // ENR-05
        if (_enrollments.Any(e => e.StudentId == studentId && e.IsActive))
        {
            return EnrollmentErrors.AlreadyEnrolled;
        }

        if (_waitlist.Any(w => w.StudentId == studentId))
        {
            return EnrollmentErrors.AlreadyWaitlisted;
        }

        Touch(now);

        if (HasFreeSeat) // ENR-02
        {
            var enrollment = AddPendingEnrollment(studentId, now, promotedFromWaitlist: false);
            return EnrollOutcome.Enrolled(enrollment);
        }

        // ENR-03
        var entry = WaitlistEntry.Create(CourseId, studentId, now);
        _waitlist.Add(entry);
        return EnrollOutcome.Waitlisted(entry, PositionOf(studentId));
    }

    /// <summary>The student cancels their own active enrollment; the seat goes to the waitlist (ENR-04).</summary>
    public Result Cancel(Guid enrollmentId, Guid studentId, DateTimeOffset now)
    {
        var enrollment = _enrollments.FirstOrDefault(e => e.Id == enrollmentId && e.StudentId == studentId);
        if (enrollment is null)
        {
            return EnrollmentErrors.EnrollmentNotFound;
        }

        var cancelled = enrollment.Cancel(now);
        if (cancelled.IsFailure)
        {
            return cancelled;
        }

        SeatsTaken--;
        Touch(now);
        Raise(new EnrollmentCancelledDomainEvent(enrollment.Id, CourseId, enrollment.StudentId, CancellationReason.StudentCancelled));

        PromoteFromWaitlist(now); // ENR-04
        return Result.Success();
    }

    /// <summary>Confirms a Pending enrollment (ENR-01). Called when its payment succeeds (BIL-06, Phase 4B).</summary>
    public Result Confirm(Guid enrollmentId, DateTimeOffset now)
    {
        var enrollment = _enrollments.FirstOrDefault(e => e.Id == enrollmentId);
        if (enrollment is null)
        {
            return EnrollmentErrors.EnrollmentNotFound;
        }

        if (enrollment.Status == EnrollmentStatus.Confirmed)
        {
            return Result.Success(); // the same PaymentSucceeded handled twice
        }

        var confirmed = enrollment.Confirm(now);
        if (confirmed.IsFailure)
        {
            return confirmed;
        }

        Touch(now);
        Raise(new EnrollmentConfirmedDomainEvent(enrollment.Id, CourseId, enrollment.StudentId));
        return Result.Success();
    }

    /*
     Phase 4B — cancellations made by the system after a Billing event (not by the student).
     Both are idempotent: an enrollment that is no longer active (not loaded) means "already done".
     */

    /// <summary>
    /// The payment failed or expired (BIL-08): the Pending enrollment is cancelled and its seat
    /// goes to the first student on the waitlist (ENR-04). Returns false when there was nothing to cancel.
    /// </summary>
    /// <param name="reason"><see cref="CancellationReason.PaymentFailed"/> or <see cref="CancellationReason.PaymentExpired"/>.</param>
    public bool CancelUnpaid(Guid enrollmentId, CancellationReason reason, DateTimeOffset now)
    {
        if (reason is not (CancellationReason.PaymentFailed or CancellationReason.PaymentExpired))
        {
            throw new ArgumentOutOfRangeException(nameof(reason), reason, "An unpaid enrollment is cancelled only for a failed or expired payment.");
        }

        var enrollment = _enrollments.FirstOrDefault(e => e.Id == enrollmentId && e.Status == EnrollmentStatus.Pending);
        if (enrollment is null)
        {
            return false;
        }

        enrollment.Cancel(now);
        SeatsTaken--;
        Touch(now);
        Raise(new EnrollmentCancelledDomainEvent(enrollment.Id, CourseId, enrollment.StudentId, reason));

        PromoteFromWaitlist(now); // ENR-04
        return true;
    }

    /// <summary>
    /// The payment was refunded (BIL-09): the (Confirmed) enrollment is cancelled and its seat goes to
    /// the first student on the waitlist (ENR-04). Returns false when there was nothing to cancel.
    /// </summary>
    public bool CancelRefunded(Guid enrollmentId, DateTimeOffset now)
    {
        var enrollment = _enrollments.FirstOrDefault(e => e.Id == enrollmentId && e.IsActive);
        if (enrollment is null)
        {
            return false;
        }

        enrollment.Cancel(now);
        SeatsTaken--;
        Touch(now);
        Raise(new EnrollmentCancelledDomainEvent(enrollment.Id, CourseId, enrollment.StudentId, CancellationReason.Refunded));

        PromoteFromWaitlist(now); // ENR-04
        return true;
    }

    /// <summary>The student leaves the waitlist.</summary>
    public Result LeaveWaitlist(Guid studentId, DateTimeOffset now)
    {
        var entry = _waitlist.FirstOrDefault(w => w.StudentId == studentId);
        if (entry is null)
        {
            return EnrollmentErrors.NotOnWaitlist;
        }

        _waitlist.Remove(entry);
        Touch(now);
        return Result.Success();
    }

    /// <summary>
    /// The course capacity changed (CRS-08). Existing seats are kept even if the new capacity is lower;
    /// if it is higher, waitlisted students take the free seats (ENR-04).
    /// </summary>
    public void ChangeCapacity(int capacity, DateTimeOffset now)
    {
        Capacity = capacity;
        Touch(now);
        PromoteFromWaitlist(now);
    }

    /// <summary>1-based position of the student on the waitlist, or null when not waitlisted.</summary>
    public int? PositionOf(Guid studentId)
    {
        var index = Waitlist.ToList().FindIndex(w => w.StudentId == studentId);
        return index < 0 ? null : index + 1;
    }

    // ENR-04: first in, first out, while seats are free.
    private void PromoteFromWaitlist(DateTimeOffset now)
    {
        while (HasFreeSeat && Waitlist.FirstOrDefault() is { } next)
        {
            _waitlist.Remove(next);
            AddPendingEnrollment(next.StudentId, now, promotedFromWaitlist: true);
        }
    }

    private StudentEnrollment AddPendingEnrollment(Guid studentId, DateTimeOffset now, bool promotedFromWaitlist)
    {
        var enrollment = StudentEnrollment.CreatePending(CourseId, studentId, now);
        _enrollments.Add(enrollment);
        SeatsTaken++;
        Raise(new EnrollmentCreatedDomainEvent(enrollment.Id, CourseId, studentId, promotedFromWaitlist));
        return enrollment;
    }

    // Updating this row on every change makes RowVersion catch concurrent writes.
    private void Touch(DateTimeOffset now)
    {
        UpdatedAt = now;
        Version++;
    }
}

/// <summary>Result of <see cref="CourseSeats.Enroll"/>: either a seat or a waitlist position.</summary>
internal sealed record EnrollOutcome(StudentEnrollment? Enrollment, WaitlistEntry? WaitlistEntry, int? WaitlistPosition)
{
    public bool IsWaitlisted => WaitlistEntry is not null;

    public static EnrollOutcome Enrolled(StudentEnrollment enrollment) => new(enrollment, null, null);

    public static EnrollOutcome Waitlisted(WaitlistEntry entry, int? position) => new(null, entry, position);
}
