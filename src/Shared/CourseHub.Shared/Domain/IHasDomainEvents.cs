namespace CourseHub.Shared.Domain;

/*
 A non-generic interface implemented by AggregateRoot<TId>, so the OutboxInterceptor can find every aggregate
 in the ChangeTracker whatever its Id type, read its events and turn them into outbox messages.
 */
/// <summary>
/// Non-generic view of an aggregate's domain events, so infrastructure (the OutboxInterceptor)
/// can find every aggregate in the change tracker regardless of its id type.
/// </summary>
public interface IHasDomainEvents
{
    IReadOnlyCollection<IDomainEvent> DomainEvents { get; }

    void ClearDomainEvents();
}
