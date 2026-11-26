namespace Cozy.Mobile.Core.Realtime;

public interface IVenueUpdates
{
  /// <summary>A venue id invalidates one venue. Null requests a fresh snapshot on connection or directory changes.</summary>
  IVenueSubscription Subscribe(Action<Guid?> changed);
}

public interface IVenueSubscription : IDisposable
{
  void Watch(IEnumerable<Guid> venueIds);
}
