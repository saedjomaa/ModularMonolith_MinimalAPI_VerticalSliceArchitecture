using CourseHub.Shared.Domain;

namespace CourseHub.Enrollment.Domain;

/// <summary>Raised when a Pending enrollment is created, directly or by promotion from the waitlist.</summary>
internal sealed record EnrollmentCreatedDomainEvent(Guid EnrollmentId, Guid CourseId, Guid StudentId, bool PromotedFromWaitlist) : IDomainEvent;

internal sealed record EnrollmentConfirmedDomainEvent(Guid EnrollmentId, Guid CourseId, Guid StudentId) : IDomainEvent;

internal sealed record EnrollmentCancelledDomainEvent(Guid EnrollmentId, Guid CourseId, Guid StudentId, CancellationReason Reason) : IDomainEvent;
