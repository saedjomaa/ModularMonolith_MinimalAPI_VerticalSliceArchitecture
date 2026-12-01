using CourseHub.Shared.Domain;

namespace CourseHub.Billing.Domain;

/// <summary>One call to the payment gateway for an invoice, kept for audit (BIL-03).</summary>
internal sealed class PaymentAttempt : Entity<Guid>
{
    /// <summary>Required by EF Core.</summary>
    private PaymentAttempt()
    {
    }

    private PaymentAttempt(Guid invoiceId, decimal amount, bool succeeded, string? gatewayReference, string? failureReason, DateTimeOffset now)
        : base(Guid.CreateVersion7())
    {
        InvoiceId = invoiceId;
        Amount = amount;
        Succeeded = succeeded;
        GatewayReference = gatewayReference;
        FailureReason = failureReason;
        AttemptedAt = now;
    }

    public Guid InvoiceId { get; private set; }

    public decimal Amount { get; private set; }

    public bool Succeeded { get; private set; }

    public string? GatewayReference { get; private set; }

    public string? FailureReason { get; private set; }

    public DateTimeOffset AttemptedAt { get; private set; }

    internal static PaymentAttempt Record(Guid invoiceId, decimal amount, PaymentOutcome outcome, DateTimeOffset now) =>
        new(invoiceId, amount, outcome.Succeeded, outcome.GatewayReference, outcome.FailureReason, now);
}

/// <summary>What the payment gateway answered.</summary>
internal sealed record PaymentOutcome(bool Succeeded, string? GatewayReference, string? FailureReason)
{
    public static PaymentOutcome Success(string reference) => new(true, reference, null);

    public static PaymentOutcome Declined(string reason) => new(false, null, reason);
}
