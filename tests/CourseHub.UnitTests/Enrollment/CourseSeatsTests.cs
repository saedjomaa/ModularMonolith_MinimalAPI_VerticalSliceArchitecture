using CourseHub.Enrollment.Domain;

namespace CourseHub.UnitTests.Enrollment;

public sealed class CourseSeatsTests
{
    private static readonly Guid CourseId = Guid.NewGuid();

    private static CourseSeats NewSeats(int capacity) => CourseSeats.Create(CourseId, capacity, TestClock.Now);

    private static StudentEnrollment Enroll(CourseSeats seats, Guid studentId) =>
        seats.Enroll(studentId, TestClock.Now).Value.Enrollment!;

    private static StudentEnrollment ActiveOf(CourseSeats seats, Guid studentId) =>
        seats.Enrollments.Single(e => e.StudentId == studentId && e.IsActive);

    // --- ENR-01: Pending → Confirmed or Cancelled

    [Fact]
    public void Enroll_FreeSeat_IsPending() // ENR-01
    {
        var seats = NewSeats(2);

        var outcome = seats.Enroll(Guid.NewGuid(), TestClock.Now).Value;

        outcome.IsWaitlisted.ShouldBeFalse();
        outcome.Enrollment!.Status.ShouldBe(EnrollmentStatus.Pending);
        seats.SeatsTaken.ShouldBe(1);
    }

    [Fact]
    public void Confirm_Pending_IsConfirmed() // ENR-01
    {
        var seats = NewSeats(2);
        var enrollment = Enroll(seats, Guid.NewGuid());

        seats.Confirm(enrollment.Id, TestClock.Now).IsSuccess.ShouldBeTrue();

        enrollment.Status.ShouldBe(EnrollmentStatus.Confirmed);
        seats.DomainEvents.OfType<EnrollmentConfirmedDomainEvent>().ShouldHaveSingleItem();
    }

    [Fact]
    public void Confirm_Cancelled_Fails() // ENR-01
    {
        var seats = NewSeats(2);
        var student = Guid.NewGuid();
        var enrollment = Enroll(seats, student);
        seats.Cancel(enrollment.Id, student, TestClock.Now);

        seats.Confirm(enrollment.Id, TestClock.Now).Error.Code.ShouldBe(EnrollmentErrors.InvalidTransitionDoc.Code);
        enrollment.Status.ShouldBe(EnrollmentStatus.Cancelled);
    }

    [Fact]
    public void Cancel_Twice_Fails() // ENR-01
    {
        var seats = NewSeats(2);
        var student = Guid.NewGuid();
        var enrollment = Enroll(seats, student);
        seats.Cancel(enrollment.Id, student, TestClock.Now);

        seats.Cancel(enrollment.Id, student, TestClock.Now).Error.Code.ShouldBe(EnrollmentErrors.AlreadyCancelled.Code);
    }

    [Fact]
    public void Cancel_OtherStudentsEnrollment_IsNotFound()
    {
        var seats = NewSeats(2);
        var enrollment = Enroll(seats, Guid.NewGuid());

        seats.Cancel(enrollment.Id, Guid.NewGuid(), TestClock.Now).Error.Code.ShouldBe(EnrollmentErrors.EnrollmentNotFound.Code);
    }

    // --- ENR-02 / ENR-03: capacity and waitlist

    [Fact]
    public void Enroll_MoreThanCapacity_NeverExceedsCapacity() // ENR-02
    {
        var seats = NewSeats(3);

        for (var i = 0; i < 10; i++)
        {
            seats.Enroll(Guid.NewGuid(), TestClock.Now);
        }

        seats.SeatsTaken.ShouldBe(3);
        seats.Enrollments.Count(e => e.IsActive).ShouldBe(3);
        seats.Waitlist.Count.ShouldBe(7);
    }

    [Fact]
    public void Enroll_Full_JoinsWaitlistInOrder() // ENR-03
    {
        var seats = NewSeats(1);
        Enroll(seats, Guid.NewGuid());
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();

        var a = seats.Enroll(first, TestClock.Now).Value;
        var b = seats.Enroll(second, TestClock.Now.AddSeconds(1)).Value;

        a.IsWaitlisted.ShouldBeTrue();
        a.WaitlistPosition.ShouldBe(1);
        b.WaitlistPosition.ShouldBe(2);
        seats.PositionOf(first).ShouldBe(1);
    }

    // --- ENR-04: the seat goes to the first on the waitlist

    [Fact]
    public void Cancel_WithWaitlist_PromotesFirstStudent() // ENR-04
    {
        var seats = NewSeats(1);
        var holder = Guid.NewGuid();
        var enrollment = Enroll(seats, holder);
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        seats.Enroll(first, TestClock.Now);
        seats.Enroll(second, TestClock.Now.AddSeconds(1));

        seats.Cancel(enrollment.Id, holder, TestClock.Now).IsSuccess.ShouldBeTrue();

        ActiveOf(seats, first).Status.ShouldBe(EnrollmentStatus.Pending);
        seats.PositionOf(first).ShouldBeNull();
        seats.PositionOf(second).ShouldBe(1);
        seats.SeatsTaken.ShouldBe(1);
        seats.DomainEvents.OfType<EnrollmentCreatedDomainEvent>().ShouldContain(e => e.StudentId == first && e.PromotedFromWaitlist);
        seats.DomainEvents.OfType<EnrollmentCancelledDomainEvent>().ShouldHaveSingleItem();
    }

    [Fact]
    public void ChangeCapacity_Increase_PromotesWaitlist() // ENR-04, CRS-08
    {
        var seats = NewSeats(1);
        Enroll(seats, Guid.NewGuid());
        seats.Enroll(Guid.NewGuid(), TestClock.Now);
        seats.Enroll(Guid.NewGuid(), TestClock.Now);

        seats.ChangeCapacity(3, TestClock.Now);

        seats.SeatsTaken.ShouldBe(3);
        seats.Waitlist.ShouldBeEmpty();
    }

    [Fact]
    public void ChangeCapacity_Decrease_KeepsExistingSeats() // CRS-08
    {
        var seats = NewSeats(3);
        for (var i = 0; i < 3; i++)
        {
            Enroll(seats, Guid.NewGuid());
        }

        seats.ChangeCapacity(1, TestClock.Now);

        seats.SeatsTaken.ShouldBe(3);
        seats.HasFreeSeat.ShouldBeFalse();
    }

    // --- ENR-05: one active enrollment or waitlist place per student

    [Fact]
    public void Enroll_Twice_Fails() // ENR-05
    {
        var seats = NewSeats(2);
        var student = Guid.NewGuid();
        Enroll(seats, student);

        seats.Enroll(student, TestClock.Now).Error.Code.ShouldBe(EnrollmentErrors.AlreadyEnrolled.Code);
    }

    [Fact]
    public void Enroll_AlreadyWaitlisted_Fails() // ENR-05
    {
        var seats = NewSeats(1);
        Enroll(seats, Guid.NewGuid());
        var student = Guid.NewGuid();
        seats.Enroll(student, TestClock.Now);

        seats.Enroll(student, TestClock.Now).Error.Code.ShouldBe(EnrollmentErrors.AlreadyWaitlisted.Code);
    }

    [Fact]
    public void Enroll_AfterCancelling_IsAllowed() // ENR-05: a cancelled enrollment is not active
    {
        var seats = NewSeats(2);
        var student = Guid.NewGuid();
        var enrollment = Enroll(seats, student);
        seats.Cancel(enrollment.Id, student, TestClock.Now);

        seats.Enroll(student, TestClock.Now).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void LeaveWaitlist_NotOnIt_Fails()
    {
        var seats = NewSeats(1);

        seats.LeaveWaitlist(Guid.NewGuid(), TestClock.Now).Error.Code.ShouldBe(EnrollmentErrors.NotOnWaitlist.Code);
    }

    [Fact]
    public void LeaveWaitlist_OnIt_RemovesStudent()
    {
        var seats = NewSeats(1);
        Enroll(seats, Guid.NewGuid());
        var student = Guid.NewGuid();
        seats.Enroll(student, TestClock.Now);

        seats.LeaveWaitlist(student, TestClock.Now).IsSuccess.ShouldBeTrue();

        seats.Waitlist.ShouldBeEmpty();
    }

    // --- Billing → Enrollment (Phase 4B)

    [Fact]
    public void Confirm_Twice_IsIdempotent() // BIL-06: the same PaymentSucceeded may arrive twice
    {
        var seats = NewSeats(2);
        var enrollment = Enroll(seats, Guid.NewGuid());
        seats.Confirm(enrollment.Id, TestClock.Now);
        seats.ClearDomainEvents();

        seats.Confirm(enrollment.Id, TestClock.Now).IsSuccess.ShouldBeTrue();

        seats.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void CancelUnpaid_Pending_CancelsAndPromotesWaitlist() // BIL-08
    {
        var seats = NewSeats(1);
        var enrollment = Enroll(seats, Guid.NewGuid());
        var waiting = Guid.NewGuid();
        seats.Enroll(waiting, TestClock.Now);

        seats.CancelUnpaid(enrollment.Id, CancellationReason.PaymentFailed, TestClock.Now).ShouldBeTrue();

        enrollment.Status.ShouldBe(EnrollmentStatus.Cancelled);
        ActiveOf(seats, waiting).Status.ShouldBe(EnrollmentStatus.Pending);
    }

    [Theory]
    [InlineData(nameof(CancellationReason.PaymentFailed))]
    [InlineData(nameof(CancellationReason.PaymentExpired))]
    public void CancelUnpaid_RaisesEventWithReason(string reasonName) // BIL-08, NTF-04
    {
        var reason = Enum.Parse<CancellationReason>(reasonName); // the enum is internal, so the test data is its name
        var seats = NewSeats(1);
        var enrollment = Enroll(seats, Guid.NewGuid());
        seats.ClearDomainEvents();

        seats.CancelUnpaid(enrollment.Id, reason, TestClock.Now);

        seats.DomainEvents.OfType<EnrollmentCancelledDomainEvent>().ShouldHaveSingleItem().Reason.ShouldBe(reason);
    }

    [Fact]
    public void CancelUnpaid_WithOtherReason_Throws()
    {
        var seats = NewSeats(1);
        var enrollment = Enroll(seats, Guid.NewGuid());

        Should.Throw<ArgumentOutOfRangeException>(() => seats.CancelUnpaid(enrollment.Id, CancellationReason.Refunded, TestClock.Now));
    }

    [Fact]
    public void Cancel_ByStudent_RaisesEventWithReason() // NTF-04
    {
        var seats = NewSeats(1);
        var student = Guid.NewGuid();
        var enrollment = Enroll(seats, student);

        seats.Cancel(enrollment.Id, student, TestClock.Now);

        seats.DomainEvents.OfType<EnrollmentCancelledDomainEvent>().ShouldHaveSingleItem().Reason.ShouldBe(CancellationReason.StudentCancelled);
    }

    [Fact]
    public void CancelUnpaid_Confirmed_DoesNothing() // BIL-08 applies to Pending only
    {
        var seats = NewSeats(1);
        var enrollment = Enroll(seats, Guid.NewGuid());
        seats.Confirm(enrollment.Id, TestClock.Now);

        seats.CancelUnpaid(enrollment.Id, CancellationReason.PaymentFailed, TestClock.Now).ShouldBeFalse();

        enrollment.Status.ShouldBe(EnrollmentStatus.Confirmed);
    }

    [Fact]
    public void CancelUnpaid_Twice_IsIdempotent() // BIL-08
    {
        var seats = NewSeats(1);
        var enrollment = Enroll(seats, Guid.NewGuid());
        seats.CancelUnpaid(enrollment.Id, CancellationReason.PaymentExpired, TestClock.Now);

        seats.CancelUnpaid(enrollment.Id, CancellationReason.PaymentExpired, TestClock.Now).ShouldBeFalse();
        seats.SeatsTaken.ShouldBe(0);
    }

    [Fact]
    public void CancelRefunded_Confirmed_CancelsAndPromotesWaitlist() // BIL-09
    {
        var seats = NewSeats(1);
        var enrollment = Enroll(seats, Guid.NewGuid());
        seats.Confirm(enrollment.Id, TestClock.Now);
        var waiting = Guid.NewGuid();
        seats.Enroll(waiting, TestClock.Now);

        seats.CancelRefunded(enrollment.Id, TestClock.Now).ShouldBeTrue();

        enrollment.Status.ShouldBe(EnrollmentStatus.Cancelled);
        ActiveOf(seats, waiting).Status.ShouldBe(EnrollmentStatus.Pending);
        seats.SeatsTaken.ShouldBe(1);
        seats.DomainEvents.OfType<EnrollmentCancelledDomainEvent>().ShouldHaveSingleItem().Reason.ShouldBe(CancellationReason.Refunded); // NTF-04
    }

    [Fact]
    public void CancelRefunded_AlreadyCancelled_DoesNothing() // BIL-09
    {
        var seats = NewSeats(1);
        var student = Guid.NewGuid();
        var enrollment = Enroll(seats, student);
        seats.Cancel(enrollment.Id, student, TestClock.Now);

        seats.CancelRefunded(enrollment.Id, TestClock.Now).ShouldBeFalse();
    }
}
