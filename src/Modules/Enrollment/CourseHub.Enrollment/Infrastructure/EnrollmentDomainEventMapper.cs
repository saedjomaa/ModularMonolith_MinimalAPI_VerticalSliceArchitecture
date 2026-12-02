using CourseHub.Enrollment.Contracts.Events;
using CourseHub.Enrollment.Domain;
using CourseHub.Shared.Domain;
using CourseHub.Shared.Events;
using CourseHub.Shared.Infrastructure.Messaging;

namespace CourseHub.Enrollment.Infrastructure;

/*
 Replaces the old EnrollmentEventPublisher: it only decides which domain event becomes which integration event.
 Publishing no longer happens here; the OutboxInterceptor writes the events to enrollment.OutboxMessages on save,
 and the OutboxProcessor delivers them to the subscribed modules in the background.
 */
/// <summary>Which Enrollment domain events leave the module, and as which integration events.</summary>
internal sealed class EnrollmentDomainEventMapper : IDomainEventMapper<EnrollmentDbContext>
{
    public IIntegrationEvent? Map(IDomainEvent domainEvent, Guid eventId, DateTimeOffset occurredAt) => domainEvent switch
    {
        EnrollmentCreatedDomainEvent e => new EnrollmentCreated(eventId, occurredAt, e.EnrollmentId, e.CourseId, e.StudentId, e.PromotedFromWaitlist),
        EnrollmentConfirmedDomainEvent e => new EnrollmentConfirmed(eventId, occurredAt, e.EnrollmentId, e.CourseId, e.StudentId),
        EnrollmentCancelledDomainEvent e => new EnrollmentCancelled(eventId, occurredAt, e.EnrollmentId, e.CourseId, e.StudentId, e.Reason.ToString()),
        _ => null
    };
}
