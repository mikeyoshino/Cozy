namespace Cozy.Mobile.Tests;

using Cozy.Mobile.Core.Mvvm;
using Xunit;

public sealed class MvvmFoundationTests
{
  [Fact]
  public void Shared_base_uses_toolkit_notification_contract()
  {
    Assert.Equal("CommunityToolkit.Mvvm.ComponentModel.ObservableObject", typeof(BaseViewModel).BaseType!.FullName);
  }

  [Fact]
  public async Task Busy_state_and_dependent_notifications_survive_async_work()
  {
    var model = new TestModel();
    var changes = new List<string?>();
    model.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
    var completion = new TaskCompletionSource();
    var work = model.Run(completion.Task);
    Assert.True(model.IsBusy);
    Assert.False(model.IsNotBusy);
    completion.SetResult();
    await work;
    Assert.False(model.IsBusy);
    Assert.Equal(2, changes.Count(x => x == nameof(model.IsNotBusy)));
  }

  [Fact]
  public void Shared_api_exposes_typed_cursor_feed()
  {
    Assert.NotNull(typeof(Cozy.Mobile.Core.Api.ICozyApi).GetMethod("GetFeedPageAsync"));
  }

  private sealed class TestModel : BaseViewModel
  {
    public Task Run(Task work)
    {
      return RunAsync(() => work);
    }
  }
}
