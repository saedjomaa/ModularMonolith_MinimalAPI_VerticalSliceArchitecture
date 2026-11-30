namespace CourseHub.Shared.Domain;

/*
    This class inherits from Entity and represents an aggregate root: the main entity that guards a group of related data. Nothing in the group is changed except through it.
   Example from this project: the CourseSeats aggregate in the Enrollment module holds the enrollments and the waitlist. An enrollment can't be added directly, only through a method such as courseSeats.Enroll(studentId), which checks the capacity (ENR-02).
   What it adds on top of Entity:
   A list of domain events: when something important happens inside the entity, it records an event with Raise(...).
   The DomainEvents property exposes the list read-only, so nobody can change it from outside.
   ClearDomainEvents() empties the list after the events are handled, so they are not handled twice.
   */
/// <summary>
/// Entry point of a consistency boundary. Collects domain events raised by its methods;
/// on save, the module's OutboxInterceptor turns them into outbox messages in the same transaction.
/// </summary>
public abstract class AggregateRoot<TId> : Entity<TId>, IHasDomainEvents
    where TId : notnull
{
    private readonly List<IDomainEvent> _domainEvents = [];

    protected AggregateRoot(TId id)
        : base(id)
    {
    }

    /// <summary>Required by EF Core.</summary>
    protected AggregateRoot()
    {
    }

    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents.AsReadOnly();

    protected void Raise(IDomainEvent domainEvent) => _domainEvents.Add(domainEvent);

    public void ClearDomainEvents() => _domainEvents.Clear();
}
