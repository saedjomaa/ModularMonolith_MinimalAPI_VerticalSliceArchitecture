namespace CourseHub.Enrollment.Domain;

/// <summary>Why an enrollment was cancelled. Carried by EnrollmentCancelled so Notifications can explain it (NTF-04).</summary>
internal enum CancellationReason
{
    /// <summary>The student cancelled it (ENR-01).</summary>
    StudentCancelled,

    /// <summary>The payment was declined (BIL-08).</summary>
    PaymentFailed,

    /// <summary>The invoice stayed unpaid past its due time (BIL-08).</summary>
    PaymentExpired,

    /// <summary>The payment was refunded (BIL-09).</summary>
    Refunded
}
