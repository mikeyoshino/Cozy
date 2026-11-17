namespace Cozy.Platform.Kernel;

/// <summary>Base for entities that are not aggregate roots.</summary>
public abstract class Entity<TId>(TId id) where TId : notnull
{
  public TId Id { get; protected set; } = id;

  public override bool Equals(object? obj) =>
    obj is Entity<TId> other && GetType() == other.GetType() && EqualityComparer<TId>.Default.Equals(Id, other.Id);

  public override int GetHashCode() => HashCode.Combine(GetType(), Id);
}

/// <summary>
/// Consistency boundary. Only aggregate roots are loaded and saved directly; every invariant is
/// enforced in the constructor / named mutations so an invalid instance cannot exist.
/// </summary>
public abstract class AggregateRoot<TId>(TId id) : Entity<TId>(id) where TId : notnull;
