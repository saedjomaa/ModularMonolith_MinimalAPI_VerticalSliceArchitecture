using CourseHub.Courses.Contracts.Events;
using CourseHub.Enrollment.Infrastructure;
using CourseHub.Shared.Events;
using CourseHub.Shared.Results;

namespace CourseHub.Enrollment.IntegrationEventHandlers;

/*
 أول Integration Event فعلي بين وحدتين:
 عندما يغيّر المدرّب سعة الكورس في وحدة Courses، تُحدّث وحدة Enrollment مقاعدها،
 وإذا أصبحت هناك مقاعد فارغة يأخذها الطلاب من قائمة الانتظار بالترتيب (ENR-04).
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
        var result = await writer.ExecuteAsync<bool>(integrationEvent.CourseId, seats =>
        {
            // No seats yet: nobody enrolled, and new seats will read the current capacity.
            seats?.ChangeCapacity(integrationEvent.Capacity, clock.GetUtcNow());
            return Task.FromResult(Result.Success(true));
        }, cancellationToken);

        if (result.IsFailure)
        {
            throw new InvalidOperationException(
                $"Could not apply capacity {integrationEvent.Capacity} to course {integrationEvent.CourseId}: {result.Error.Description}");
        }
    }
}
