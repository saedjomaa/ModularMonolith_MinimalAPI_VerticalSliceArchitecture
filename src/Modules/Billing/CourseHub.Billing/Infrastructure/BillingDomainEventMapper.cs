using CourseHub.Billing.Contracts.Events;
using CourseHub.Billing.Domain;
using CourseHub.Shared.Domain;
using CourseHub.Shared.Events;
using CourseHub.Shared.Infrastructure.Messaging;

namespace CourseHub.Billing.Infrastructure;

/// <summary>
/// Phase 4B: which Billing domain events leave the module, and as which integration events.
/// The OutboxInterceptor calls it on SaveChanges and writes the result to billing.OutboxMessages.
/// </summary>
internal sealed class BillingDomainEventMapper : IDomainEventMapper<BillingDbContext>
{
    public IIntegrationEvent? Map(IDomainEvent domainEvent, Guid eventId, DateTimeOffset occurredAt) => domainEvent switch
    {
        PaymentSucceededDomainEvent e => new PaymentSucceeded(eventId, occurredAt, e.InvoiceId, e.EnrollmentId, e.CourseId, e.StudentId, e.Amount),
        PaymentFailedDomainEvent e => new PaymentFailed(eventId, occurredAt, e.InvoiceId, e.EnrollmentId, e.CourseId, e.StudentId, e.Reason),
        PaymentExpiredDomainEvent e => new PaymentExpired(eventId, occurredAt, e.InvoiceId, e.EnrollmentId, e.CourseId, e.StudentId),
        RefundCompletedDomainEvent e => new RefundCompleted(eventId, occurredAt, e.InvoiceId, e.EnrollmentId, e.CourseId, e.StudentId, e.Amount),
        _ => null
    };
}
