namespace Cozy.Mobile.Tests.Fakes;

using Cozy.Mobile.Core.Location;

/// <summary>Location provider returning a scripted result and counting requests.</summary>
public sealed class FakeLocationProvider(LocationResult result) : ILocationProvider
{
  public LocationResult Result { get; set; } = result;
  public LocationResult? Recent { get; set; }

  public int Calls { get; private set; }

  public Task<LocationResult> GetRecentOrCurrentAsync(CancellationToken cancellationToken)
  {
    if (Recent is null)
    {
      return GetCurrentAsync(cancellationToken);
    }
    return Task.FromResult(Recent);
  }

  public Task<LocationResult> GetCurrentAsync(CancellationToken cancellationToken = default)
  {
    Calls++;
    return Task.FromResult(Result);
  }
}
