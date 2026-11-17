namespace Cozy.Mobile.Tests.Fakes;

using Cozy.Mobile.Core.Location;

/// <summary>Location provider returning a scripted result and counting requests.</summary>
public sealed class FakeLocationProvider(LocationResult result) : ILocationProvider
{
  public LocationResult Result { get; set; } = result;

  public int Calls { get; private set; }

  public Task<LocationResult> GetCurrentAsync(CancellationToken cancellationToken = default)
  {
    Calls++;
    return Task.FromResult(Result);
  }
}
