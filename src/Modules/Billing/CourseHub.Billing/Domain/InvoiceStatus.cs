namespace CourseHub.Billing.Domain;

/// <summary>
/// Unpaid → Paid → Refunded, or Unpaid → Failed / Expired / Cancelled.
/// Only <see cref="Unpaid"/> can still be paid or changed.
/// </summary>
internal enum InvoiceStatus
{
    /// <summary>Waiting for payment until its due time (BIL-04).</summary>
    Unpaid,

    /// <summary>Paid; can no longer be changed (BIL-02); refundable for 14 days (BIL-05).</summary>
    Paid,

    /// <summary>The payment attempt was declined (BIL-03).</summary>
    Failed,

    /// <summary>Not paid within the payment window (BIL-04).</summary>
    Expired,

    /// <summary>Closed without payment because its enrollment was cancelled (BIL-10, Phase 4B).</summary>
    Cancelled,

    /// <summary>Paid, then refunded within 14 days (BIL-05).</summary>
    Refunded
}
