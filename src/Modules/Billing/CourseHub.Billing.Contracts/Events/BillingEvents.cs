using CourseHub.Shared.Events;

namespace CourseHub.Billing.Contracts.Events;

/*
 Phase 4B — events the Billing module publishes for other modules.
 Each one carries EnrollmentId and CourseId, so Enrollment can load the course's seats and find the enrollment.
 - PaymentSucceeded → Enrollment confirms the enrollment (BIL-06).
 - PaymentFailed    → Enrollment cancels it; the seat goes to the waitlist (BIL-08).
 - PaymentExpired   → Enrollment cancels it; the seat goes to the waitlist (BIL-08).
 - RefundCompleted  → Enrollment cancels it; the seat goes to the waitlist (BIL-09).
 */

/// <summary>The invoice was paid (BIL-03). Enrollment confirms the enrollment (BIL-06).</summary>
public sealed record PaymentSucceeded(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid InvoiceId,
    Guid EnrollmentId,
    Guid CourseId,
    Guid StudentId,
    decimal Amount) : IIntegrationEvent;

/// <summary>The gateway declined the payment (BIL-03). Enrollment cancels the enrollment (BIL-08).</summary>
public sealed record PaymentFailed(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid InvoiceId,
    Guid EnrollmentId,
    Guid CourseId,
    Guid StudentId,
    string? Reason) : IIntegrationEvent;

/// <summary>The invoice stayed unpaid past its due time (BIL-04). Enrollment cancels the enrollment (BIL-08).</summary>
public sealed record PaymentExpired(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid InvoiceId,
    Guid EnrollmentId,
    Guid CourseId,
    Guid StudentId) : IIntegrationEvent;

/// <summary>The paid invoice was refunded (BIL-05). Enrollment cancels the enrollment; the seat goes to the waitlist (BIL-09).</summary>
public sealed record RefundCompleted(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid InvoiceId,
    Guid EnrollmentId,
    Guid CourseId,
    Guid StudentId,
    decimal Amount) : IIntegrationEvent;
