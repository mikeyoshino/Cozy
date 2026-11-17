namespace Cozy.User.App.Features.Feed;

using System.Collections.ObjectModel;
using Cozy.Contracts.Features.Feed.GetFeed;
using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Core.Mvvm;

public sealed class FeedViewModel : BaseViewModel
{
  private readonly ICozyApi _api;

  public FeedViewModel(ICozyApi api)
  {
    _api = api;
    RefreshCommand = new AsyncCommand(LoadAsync);
  }

  public ObservableCollection<FeedPost> Posts { get; } = [];

  public AsyncCommand RefreshCommand { get; }

  public override Task OnAppearingAsync() => Posts.Count == 0 ? LoadAsync() : Task.CompletedTask;

  private Task LoadAsync() => RunAsync(async () =>
  {
    var result = await _api.GetFeedAsync(new GetFeedQuery());

    if (!result.Success || result.Data is null)
    {
      Error = result.Message ?? "โหลดฟีดไม่สำเร็จ";
      return;
    }

    Posts.Clear();

    foreach (var post in result.Data.Posts)
    {
      Posts.Add(post);
    }
  });
}
