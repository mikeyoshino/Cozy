namespace Cozy.Mobile.Core.Feed;

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cozy.Contracts.Features.Feed.V2;
using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Core.Location;

public class FeedTimeline : ObservableObject
{
  private readonly Func<string, string> translate;
  public ICozyApi Api { get; }
  public ObservableCollection<PostDetails> Posts { get; } = [];
  public IAsyncRelayCommand More { get; }
  private readonly HashSet<Guid> seen = [];
  private CancellationTokenSource generation = new();
  private string? cursor;
  private bool hasMore = true;
  private bool loading;
  private string message = "";
  public string Message { get => message; private set => SetProperty(ref message, value); }
  public string Query { get; set; } = "";
  public bool Saved { get; set; }
  public string Mode { get; set; } = "all";
  public GeoPoint? Nearby { get; set; }
  public FeedTimeline(ICozyApi api, Func<string, string> translate)
  {
    Api = api;
    this.translate = translate;
    More = new AsyncRelayCommand(LoadAsync);
  }

  public CancellationToken RequestLifetime => generation.Token;
  public event EventHandler? PageLoaded;

  public void ResetAccount()
  {
    Query = "";
    Saved = false;
    Mode = "all";
    Nearby = null;
    ClearPages(false);
  }

  private void ClearPages(bool allowFetch)
  {
    generation.Cancel();
    generation.Dispose();
    generation = new();
    loading = false;
    hasMore = allowFetch;
    cursor = null;
    seen.Clear();
    Posts.Clear();
    Message = "";
  }

  public Task RefreshAsync()
  {
    ClearPages(true);
    return LoadAsync();
  }

  public async Task LoadAsync()
  {
    if (loading || !hasMore)
    {
      return;
    }

    var ct = generation.Token;
    loading = true;
    Message = translate("Loading");
    try
    {
      var query = new FeedQuery(cursor, Mode: Mode, Q: Query, Latitude: Nearby?.Latitude, Longitude: Nearby?.Longitude);
      var result = Saved ? await Api.GetSavedFeedPostsAsync(query, ct) : await Api.GetFeedPageAsync(query, ct);
      ct.ThrowIfCancellationRequested();
      if (!result.Success) { Message = result.UserMessage ?? translate("NetworkError"); return; }
      var page = result.Data!;
      foreach (var post in page.Items)
      {
        if (seen.Add(post.Id))
        {
          Posts.Add(post);
        }
      }
      hasMore = page.HasMore && page.NextCursor is not null && page.NextCursor != cursor;
      cursor = page.NextCursor;
      Message = hasMore ? translate("LoadMore") : translate(Posts.Count == 0 ? Saved ? "EmptySaved" : "EmptyFeed" : "CaughtUp");
      PageLoaded?.Invoke(this, EventArgs.Empty);
    }
    catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    catch (HttpRequestException) { if (!ct.IsCancellationRequested)
      {
        Message = translate("NetworkError");
      }
    }
    catch (OperationCanceledException) { Message = translate("NetworkError"); }
    finally { if (!ct.IsCancellationRequested)
      {
        loading = false;
      }
    }
  }

  public void Prepend(PostDetails post)
  {
    if (seen.Add(post.Id))
    {
      Posts.Insert(0, post);
    }
    else
    {
      Replace(post);
    }

    if (!hasMore)
    {
      Message = translate("CaughtUp");
    }
  }

  public void Replace(PostDetails post)
  {
    var previous = Posts.FirstOrDefault(item => item.Id == post.Id);
    if (previous is not null)
    {
      Posts[Posts.IndexOf(previous)] = post;
    }
  }
}
