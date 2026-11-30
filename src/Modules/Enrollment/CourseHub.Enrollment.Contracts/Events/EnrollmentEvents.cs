using System;

using CourseHub.Shared.Events;

namespace CourseHub.Enrollment.Contracts.Events;

/*
 Events the Enrollment module publishes for other modules:
 - EnrollmentCreated: a new Pending enrollment (directly, or after the student leaves the waitlist). Billing will listen to create an invoice.
 - EnrollmentConfirmed: the enrollment became Confirmed. Notifications will listen.
 - EnrollmentCancelled: the enrollment was cancelled.
 */

/// <summary>A new Pending enrollment (direct, or promoted from the waitlist). Billing will create an invoice (BIL-01).</summary>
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

/// <summary>An enrollment was Cancelled (ENR-01); its seat went to the waitlist (ENR-04).</summary>
public sealed record EnrollmentCancelled(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid EnrollmentId,
    Guid CourseId,
    Guid StudentId) : IIntegrationEvent;
