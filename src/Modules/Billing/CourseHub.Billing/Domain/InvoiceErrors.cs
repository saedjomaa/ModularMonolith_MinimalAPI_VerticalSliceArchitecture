using CourseHub.Shared.Results;

namespace CourseHub.Billing.Domain;

internal static class InvoiceErrors
{
    public static readonly Error NotFound =
        Error.NotFound("Billing.InvoiceNotFound", "The invoice was not found.");

    public static readonly Error AlreadyPaid =
        Error.Conflict("Billing.AlreadyPaid", "The invoice is already paid.");

    public static readonly Error PaymentWindowClosed =
        Error.Conflict("Billing.PaymentWindowClosed", "The payment time for this invoice has passed; the invoice has expired."); // BIL-04

    public static readonly Error NotPaid =
        Error.Conflict("Billing.NotPaid", "Only a paid invoice can be refunded.");

    public static readonly Error RefundWindowClosed =
        Error.Conflict("Billing.RefundWindowClosed", "A refund is allowed only within 14 days of payment."); // BIL-05

    public static readonly Error NotOverdue =
        Error.Conflict("Billing.NotOverdue", "The invoice is not overdue.");

    public static readonly Error DuplicateEnrollment =
        Error.Conflict("Billing.DuplicateEnrollment", "An invoice already exists for this enrollment.");

    public static readonly Error ConcurrencyConflict =
        Error.Conflict("Billing.ConcurrencyConflict", "The invoice was changed by another request. Reload it and try again.");

    public static readonly Error InvalidAmount =
        Error.Validation("Billing.InvalidAmount", $"The amount must be between {Invoice.MinAmount} and {Invoice.MaxAmount}.", "amount");

    /// <summary>Representative error for documentation of <see cref="NotOpen"/>.</summary>
    public static readonly Error NotOpenDoc =
        Error.Conflict("Billing.InvoiceClosed", "The invoice is closed (failed, expired, cancelled or refunded).");

    public static Error NotOpen(InvoiceStatus status) =>
        Error.Conflict(NotOpenDoc.Code, $"The invoice is {status} and can no longer be paid.");
}
