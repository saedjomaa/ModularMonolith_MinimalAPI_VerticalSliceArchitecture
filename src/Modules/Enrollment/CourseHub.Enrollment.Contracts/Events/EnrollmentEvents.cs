using System;

using CourseHub.Shared.Events;

namespace CourseHub.Enrollment.Contracts.Events;

/*
 أحداث تنشرها وحدة Enrollment لباقي الوحدات:
 - EnrollmentCreated: تسجيل جديد بحالة Pending (مباشرة أو بعد خروج الطالب من قائمة الانتظار). ستستمع له Billing لإنشاء فاتورة.
 - EnrollmentConfirmed: التسجيل أصبح مؤكدًا. ستستمع له Notifications.
 - EnrollmentCancelled: التسجيل أُلغي.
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
