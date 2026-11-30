namespace CourseHub.Shared.Events;


/*
 A module that wants to react to an event writes a class that implements this interface and puts it in its own IntegrationEventHandlers folder.
 */
public interface IIntegrationEventHandler<in TEvent>
    where TEvent : IIntegrationEvent
{
    Task HandleAsync(TEvent integrationEvent, CancellationToken cancellationToken);
}
