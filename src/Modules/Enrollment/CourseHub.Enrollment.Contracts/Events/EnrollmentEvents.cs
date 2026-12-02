using System;

using CourseHub.Shared.Events;

namespace CourseHub.Enrollment.Contracts.Events;

/*
 Events the Enrollment module publishes for other modules:
 - EnrollmentCreated: a new Pending enrollment (directly, or after the student leaves the waitlist). Billing creates an invoice.
 - EnrollmentConfirmed: the enrollment became Confirmed. Notifications will listen.
 - EnrollmentCancelled: the enrollment was cancelled, with the reason. Billing cancels the invoice if it is unpaid;
   Notifications tells the student.
 */

/// <summary>A new Pending enrollment (direct, or promoted from the waitlist). Billing creates an invoice (BIL-01).</summary>
public sealed record EnrollmentCreated(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid EnrollmentId,
    Guid CourseId,
    Guid StudentId,
    bool PromotedFromWaitlist) : IIntegrationEvent;

/// <summary>An enrollment became Confirmed (ENR-01). Notifications will message the student (NTF-01).</summary>
public sealed record EnrollmentConfirmed(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid EnrollmentId,
    Guid CourseId,
    Guid StudentId) : IIntegrationEvent;

/// <summary>
/// An enrollment was Cancelled (ENR-01). Billing cancels its invoice if unpaid (BIL-10);
/// Notifications tells the student why (NTF-04).
/// </summary>
/// <param name="Reason">One of <see cref="CancellationReasons"/>. Null in events written before this field existed.</param>
public sealed record EnrollmentCancelled(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid EnrollmentId,
    Guid CourseId,
    Guid StudentId,
    string? Reason) : IIntegrationEvent;

/// <summary>The values of <see cref="EnrollmentCancelled.Reason"/>.</summary>
public static class CancellationReasons
{
    public const string StudentCancelled = nameof(StudentCancelled);
    public const string PaymentFailed = nameof(PaymentFailed);
    public const string PaymentExpired = nameof(PaymentExpired);
    public const string Refunded = nameof(Refunded);
}
