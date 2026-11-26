namespace Cozy.User.App.Features.Feed;

using System.Resources;
using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Core.Feed;

public sealed class FeedViewModel(ICozyApi api) : FeedTimeline(api, T)
{
  private static readonly ResourceManager Strings = new("Cozy.User.App.Features.Feed.FeedStrings", typeof(FeedViewModel).Assembly);
  internal static string T(string key) => Strings.GetString(key) ?? key;
}
