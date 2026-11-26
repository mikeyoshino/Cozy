namespace Cozy.Mobile.Tests;

using Cozy.Mobile.Core.Realtime;
using Xunit;

public sealed class VenueSnapshotSessionTests
{
  [Fact]
  public async Task Pushes_during_a_failed_snapshot_are_coalesced_and_dismissal_unsubscribes()
  {
    var updates = new TestUpdates();
    using var session = new VenueSnapshotSession(updates);
    var first = Guid.NewGuid();
    var second = Guid.NewGuid();
    var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var received = new TaskCompletionSource<IReadOnlySet<Guid>?>(TaskCreationOptions.RunContinuationsAsynchronously);
    var reads = 0;
    session.Watch([first, second]);
    var running = session.RunAsync(async (changed, token) =>
    {
      if (++reads == 1)
      {
        Assert.Null(changed);
        await release.Task.WaitAsync(token);
        throw new HttpRequestException("Offline");
      }
      received.SetResult(changed);
    });
    updates.Emit(first);
    updates.Emit(second);
    updates.Emit(first);
    release.SetResult();
    var batch = await received.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    Assert.NotNull(batch);
    Assert.True(batch.SetEquals([first, second]));
    session.Dispose();
    session.Dispose();
    updates.Emit(second);
    await running;
    Assert.Equal(2, reads);
    Assert.Equal(1, updates.Unsubscribed);
  }

  private sealed class TestUpdates : IVenueUpdates, IVenueSubscription
  {
    private Action<Guid?>? _notify;
    public int Unsubscribed { get; private set; }
    public IVenueSubscription Subscribe(Action<Guid?> changed) { _notify = changed; return this; }
    public void Watch(IEnumerable<Guid> venueIds) { }
    public void Emit(Guid id) => _notify?.Invoke(id);
    public void Dispose() => Unsubscribed++;
  }
}
