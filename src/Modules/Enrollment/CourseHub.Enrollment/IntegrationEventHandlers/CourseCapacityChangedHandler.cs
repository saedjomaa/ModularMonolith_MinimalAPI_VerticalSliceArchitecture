using CourseHub.Courses.Contracts.Events;
using CourseHub.Enrollment.Domain;
using CourseHub.Enrollment.Infrastructure;
using CourseHub.Shared.Events;
using CourseHub.Shared.Results;

namespace CourseHub.Enrollment.IntegrationEventHandlers;

/*
 The first real integration event between two modules:
 when the instructor changes a course's capacity in the Courses module, the Enrollment module updates its seats,
 and if seats became free, waitlisted students take them in order (ENR-04).
 */
/// <summary>
/// Courses → Enrollment: keeps the seats' capacity in sync with the course (CRS-08) and
/// promotes waitlisted students into newly free seats (ENR-04).
/// </summary>
internal sealed class CourseCapacityChangedHandler(SeatsWriter writer, TimeProvider clock)
    : IIntegrationEventHandler<CourseCapacityChanged>
{
    public async Task HandleAsync(CourseCapacityChanged integrationEvent, CancellationToken cancellationToken)
    {
        var result = await writer.ExecuteAsync<bool>(integrationEvent.CourseId, ApplyCapacity, cancellationToken);
        if (result.IsFailure)
        {
            throw new InvalidOperationException(
                $"Could not apply capacity {integrationEvent.Capacity} to course {integrationEvent.CourseId}: {result.Error.Description}");
        }

        // The change SeatsWriter applies (again on every retry).
        Task<Result<bool>> ApplyCapacity(CourseSeats? seats)
        {
            // No seats yet: nobody enrolled, and new seats will read the current capacity.
            seats?.ChangeCapacity(integrationEvent.Capacity, clock.GetUtcNow());
            return Task.FromResult(Result.Success(true));
        }
    }
}
