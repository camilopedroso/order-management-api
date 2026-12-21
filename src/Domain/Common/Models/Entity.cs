namespace OrderManagement.Domain.Common.Models;

/// <summary>
///     Base class of the entities: two entities are equal when they have the
///     same type and the same identity, whatever the state of their
///     properties.
/// </summary>
/// <typeparam name="TId">
///     The type of the identity. Generic because the identities differ: an
///     order has an <c>OrderId</c> (ORD-10001), while a product is identified
///     by its code (PROD-001), which the API clients already use.
/// </typeparam>
public abstract class Entity<TId> : IEquatable<Entity<TId>>
    where TId : notnull
{
    // Each entity checks its own identity before calling this constructor
    // (a blank code, for example): the rule depends on the type of TId.
    protected Entity(TId id)
    {
        Id = id;
    }

    public TId Id { get; private init; }

    public bool Equals(Entity<TId>? other)
    {
        bool equal = other is not null
            && other.GetType() == GetType()
            && EqualityComparer<TId>.Default.Equals(Id, other.Id);

        return equal;
    }

    public override bool Equals(object? obj)
    {
        bool equal = Equals(obj as Entity<TId>);
        return equal;
    }

    public override int GetHashCode()
    {
        int hashCode = Id.GetHashCode();
        return hashCode;
    }

    public static bool operator ==(Entity<TId>? left, Entity<TId>? right)
    {
        bool equal = Equals(left, right);
        return equal;
    }

    public static bool operator !=(Entity<TId>? left, Entity<TId>? right)
    {
        bool different = !Equals(left, right);
        return different;
    }
}
