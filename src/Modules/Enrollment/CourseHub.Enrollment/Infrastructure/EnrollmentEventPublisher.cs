using CourseHub.Enrollment.Contracts.Events;
using CourseHub.Enrollment.Domain;
using CourseHub.Shared.Domain;
using CourseHub.Shared.Events;

namespace CourseHub.Enrollment.Infrastructure;

/*
 يحوّل أحداث الـ Domain (داخل الوحدة) إلى Integration Events (لباقي الوحدات) بعد نجاح الحفظ، ثم ينشرها.
 هذا أول استخدام فعلي لـ DomainEvents في AggregateRoot.
 */
/// <summary>Maps the aggregate's domain events to integration events and publishes them after a successful save.</summary>
internal sealed class EnrollmentEventPublisher(IEventBus eventBus, TimeProvider clock)
{
    public async Task PublishAsync(CourseSeats seats, CancellationToken cancellationToken)
    {
        var domainEvents = seats.DomainEvents.ToList();
        seats.ClearDomainEvents();

        foreach (var domainEvent in domainEvents)
        {
            switch (ToIntegrationEvent(domainEvent))
            {
                case EnrollmentCreated e: await eventBus.PublishAsync(e, cancellationToken); break;
                case EnrollmentConfirmed e: await eventBus.PublishAsync(e, cancellationToken); break;
                case EnrollmentCancelled e: await eventBus.PublishAsync(e, cancellationToken); break;
            }
        }
    }

    private IIntegrationEvent? ToIntegrationEvent(IDomainEvent domainEvent)
    {
        var id = Guid.CreateVersion7();
        var now = clock.GetUtcNow();

        return domainEvent switch
        {
            EnrollmentCreatedDomainEvent e => new EnrollmentCreated(id, now, e.EnrollmentId, e.CourseId, e.StudentId, e.PromotedFromWaitlist),
            EnrollmentConfirmedDomainEvent e => new EnrollmentConfirmed(id, now, e.EnrollmentId, e.CourseId, e.StudentId),
            EnrollmentCancelledDomainEvent e => new EnrollmentCancelled(id, now, e.EnrollmentId, e.CourseId, e.StudentId),
            _ => null
        };
    }
}
