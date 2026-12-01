using CourseHub.Shared.Domain;

namespace CourseHub.Billing.Domain;

/*
 Phase 4B: the invoice raises these when its status changes. They stay inside Billing until
 BillingDomainEventMapper turns them into the Billing.Contracts integration events (outbox).
 */

internal sealed record PaymentSucceededDomainEvent(Guid InvoiceId, Guid EnrollmentId, Guid CourseId, Guid StudentId, decimal Amount) : IDomainEvent;

internal sealed record PaymentFailedDomainEvent(Guid InvoiceId, Guid EnrollmentId, Guid CourseId, Guid StudentId, string? Reason) : IDomainEvent;

internal sealed record PaymentExpiredDomainEvent(Guid InvoiceId, Guid EnrollmentId, Guid CourseId, Guid StudentId) : IDomainEvent;

internal sealed record RefundCompletedDomainEvent(Guid InvoiceId, Guid EnrollmentId, Guid CourseId, Guid StudentId, decimal Amount) : IDomainEvent;
