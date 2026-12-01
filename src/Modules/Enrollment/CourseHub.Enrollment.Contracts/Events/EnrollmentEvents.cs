using System;

using CourseHub.Shared.Events;

namespace CourseHub.Enrollment.Contracts.Events;

/*
 Events the Enrollment module publishes for other modules:
 - EnrollmentCreated: a new Pending enrollment (directly, or after the student leaves the waitlist). Billing creates an invoice.
 - EnrollmentConfirmed: the enrollment became Confirmed. Notifications will listen.
 - EnrollmentCancelled: the enrollment was cancelled. Billing cancels the invoice if it is unpaid.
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

/// <summary>An enrollment was Cancelled (ENR-01). Billing cancels its invoice if unpaid (BIL-10).</summary>
public sealed record EnrollmentCancelled(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid EnrollmentId,
    Guid CourseId,
    Guid StudentId) : IIntegrationEvent;
