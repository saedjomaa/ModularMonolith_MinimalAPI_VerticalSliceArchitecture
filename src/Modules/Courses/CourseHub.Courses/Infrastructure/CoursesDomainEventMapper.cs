using CourseHub.Courses.Contracts.Events;
using CourseHub.Courses.Domain;
using CourseHub.Shared.Domain;
using CourseHub.Shared.Events;
using CourseHub.Shared.Infrastructure.Messaging;

namespace CourseHub.Courses.Infrastructure;

/// <summary>Which Courses domain events leave the module, and as which integration events.</summary>
internal sealed class CoursesDomainEventMapper : IDomainEventMapper<CoursesDbContext>
{
    public IIntegrationEvent? Map(IDomainEvent domainEvent, Guid eventId, DateTimeOffset occurredAt) => domainEvent switch
    {
        CourseCapacityChangedDomainEvent e => new CourseCapacityChanged(eventId, occurredAt, e.CourseId, e.Capacity),
        _ => null
    };
}
