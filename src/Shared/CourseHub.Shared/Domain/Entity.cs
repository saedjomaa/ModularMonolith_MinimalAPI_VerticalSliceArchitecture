namespace CourseHub.Shared.Domain;

/*
     The base class of every entity. An entity is something with a fixed identity (Id), such as a course, an invoice or a student.
    What it provides:
    The Id property: of a generic type TId, so it can be a Guid or anything else. It is protected init: set once at creation and never changed from outside the entity.
    Two constructors:
    Entity(TId id): for creating the entity in code.
    Entity() without parameters: needed by EF Core when it reads the entity from the database.
*/
/// <summary>
/// Base class for entities. Two entities are equal when they have the same type and id.
/// </summary>
public abstract class Entity<TId> : IEquatable<Entity<TId>>
    where TId : notnull
{
    protected Entity(TId id) => Id = id;

    /// <summary>Required by EF Core.</summary>
    protected Entity()
    {
        Id = default!;
    }

    public TId Id { get; protected init; }

    public bool Equals(Entity<TId>? other) =>
        other is not null && other.GetType() == GetType() && EqualityComparer<TId>.Default.Equals(Id, other.Id);

    public override bool Equals(object? obj) => obj is Entity<TId> other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(GetType(), Id);
}
