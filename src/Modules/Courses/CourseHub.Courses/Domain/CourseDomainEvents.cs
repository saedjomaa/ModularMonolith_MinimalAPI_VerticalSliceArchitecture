using CourseHub.Shared.Domain;

namespace CourseHub.Courses.Domain;

/// <summary>Raised by <see cref="Course.Update"/> when the capacity changes (CRS-08).</summary>
internal sealed record CourseCapacityChangedDomainEvent(Guid CourseId, int Capacity) : IDomainEvent;
