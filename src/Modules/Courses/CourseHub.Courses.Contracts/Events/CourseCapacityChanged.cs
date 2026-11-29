using CourseHub.Shared.Events;

namespace CourseHub.Courses.Contracts.Events;

/// <summary>
/// The capacity of a course changed (CRS-08). Enrollment updates its seats and, if seats
/// became free, promotes students from the waitlist (ENR-04).
/// </summary>
public sealed record CourseCapacityChanged(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid CourseId,
    int Capacity) : IIntegrationEvent;
