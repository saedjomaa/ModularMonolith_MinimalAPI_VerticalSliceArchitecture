using CourseHub.Shared.Domain;
using CourseHub.Shared.Results;

namespace CourseHub.Billing.Domain;

/*
 The invoice is the Billing module's aggregate, and all its rules live here:
 - BIL-02: a paid invoice can't be changed. The amount is set once in Create and nothing changes it
   (decision 2026-12-01: no amount-change feature), so this holds for every invoice.
 - BIL-03: a payment attempt succeeds or fails; every attempt is recorded.
 - BIL-04: an invoice still unpaid at its due time (created + payment window) expires.
 - BIL-05: a paid invoice can be refunded within 14 days of payment only.
 - BIL-10: an unpaid invoice is cancelled when its enrollment is cancelled.
 EnrollmentId, CourseId and StudentId are plain ids from other modules (no foreign keys).
 Phase 4B: every status change raises a domain event (Payment*, RefundCompleted); the outbox sends it to Enrollment.
 */
/// <summary>What a student owes for one enrollment, and its payment history. Owns BIL-02 … BIL-05.</summary>
internal sealed class Invoice : AggregateRoot<Guid>
{
    public const double MinAmount = 0.01;
    public const double MaxAmount = 1_000_000;
    public static readonly TimeSpan RefundWindow = TimeSpan.FromDays(14); // BIL-05

    private readonly List<PaymentAttempt> _attempts = [];

    /// <summary>Required by EF Core.</summary>
    private Invoice()
    {
    }

    private Invoice(Guid enrollmentId, Guid courseId, Guid studentId, decimal amount, DateTimeOffset now, TimeSpan paymentWindow)
        : base(Guid.CreateVersion7())
    {
        EnrollmentId = enrollmentId;
        CourseId = courseId;
        StudentId = studentId;
        Amount = amount;
        Status = InvoiceStatus.Unpaid;
        CreatedAt = now;
        DueAt = now + paymentWindow; // BIL-04
    }

    public Guid EnrollmentId { get; private set; }

    public Guid CourseId { get; private set; }

    /// <summary>The student who owes the invoice (a user id).</summary>
    public Guid StudentId { get; private set; }

    public decimal Amount { get; private set; }

    public InvoiceStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>After this moment an unpaid invoice expires (BIL-04).</summary>
    public DateTimeOffset DueAt { get; private set; }

    public DateTimeOffset? PaidAt { get; private set; }

    public DateTimeOffset? RefundedAt { get; private set; }

    /// <summary>When it became Failed, Expired or Cancelled.</summary>
    public DateTimeOffset? ClosedAt { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public IReadOnlyCollection<PaymentAttempt> Attempts => _attempts.AsReadOnly();

    /// <summary>Last moment a refund is allowed (BIL-05); null while unpaid.</summary>
    public DateTimeOffset? RefundableUntil => PaidAt + RefundWindow;

    public static Result<Invoice> Create(
        Guid enrollmentId, Guid courseId, Guid studentId, decimal amount, DateTimeOffset now, TimeSpan paymentWindow)
    {
        if (!IsValidAmount(amount))
        {
            return InvoiceErrors.InvalidAmount;
        }

        return new Invoice(enrollmentId, courseId, studentId, decimal.Round(amount, 2), now, paymentWindow);
    }

    public bool IsOverdue(DateTimeOffset now) => Status == InvoiceStatus.Unpaid && now >= DueAt;

    /// <summary>Checks that the invoice can be paid now; call it before charging the gateway.</summary>
    public Result EnsurePayable(DateTimeOffset now)
    {
        if (Status == InvoiceStatus.Paid)
        {
            return InvoiceErrors.AlreadyPaid;
        }

        if (Status != InvoiceStatus.Unpaid)
        {
            return InvoiceErrors.NotOpen(Status);
        }

        return now >= DueAt ? InvoiceErrors.PaymentWindowClosed : Result.Success(); // BIL-04
    }

    /// <summary>Records the gateway's answer: Paid on success, Failed when declined (BIL-03).</summary>
    public Result RecordPayment(PaymentOutcome outcome, DateTimeOffset now)
    {
        var payable = EnsurePayable(now);
        if (payable.IsFailure)
        {
            return payable;
        }

        _attempts.Add(PaymentAttempt.Record(Id, Amount, outcome, now));

        if (outcome.Succeeded)
        {
            Status = InvoiceStatus.Paid;
            PaidAt = now;
            Raise(new PaymentSucceededDomainEvent(Id, EnrollmentId, CourseId, StudentId, Amount)); // 4B → BIL-06
        }
        else
        {
            Status = InvoiceStatus.Failed;
            ClosedAt = now;
            Raise(new PaymentFailedDomainEvent(Id, EnrollmentId, CourseId, StudentId, outcome.FailureReason)); // 4B → BIL-08
        }

        return Result.Success();
    }

    /// <summary>Closes an unpaid invoice whose due time has passed (BIL-04).</summary>
    public Result Expire(DateTimeOffset now)
    {
        if (!IsOverdue(now))
        {
            return InvoiceErrors.NotOverdue;
        }

        Status = InvoiceStatus.Expired;
        ClosedAt = now;
        Raise(new PaymentExpiredDomainEvent(Id, EnrollmentId, CourseId, StudentId)); // 4B → BIL-08
        return Result.Success();
    }

    /// <summary>
    /// The enrollment was cancelled while the invoice is still unpaid, so nobody should pay it any more (BIL-10).
    /// Returns false when there was nothing to cancel (already paid, failed, expired or cancelled).
    /// Raises no event: the enrollment is already cancelled.
    /// </summary>
    public bool CancelIfUnpaid(DateTimeOffset now)
    {
        if (Status != InvoiceStatus.Unpaid)
        {
            return false;
        }

        Status = InvoiceStatus.Cancelled;
        ClosedAt = now;
        return true;
    }

    // BIL-05
    public Result Refund(DateTimeOffset now)
    {
        if (Status != InvoiceStatus.Paid)
        {
            return InvoiceErrors.NotPaid;
        }

        if (now > RefundableUntil)
        {
            return InvoiceErrors.RefundWindowClosed;
        }

        Status = InvoiceStatus.Refunded;
        RefundedAt = now;
        Raise(new RefundCompletedDomainEvent(Id, EnrollmentId, CourseId, StudentId, Amount)); // 4B → BIL-09
        return Result.Success();
    }

    private static bool IsValidAmount(decimal amount) => amount >= (decimal)MinAmount && amount <= (decimal)MaxAmount;
}
