namespace Cozy.Mobile.Tests;

using System.Net;
using System.Net.Http.Headers;
using Cozy.Contracts.Features.Feed.V2;
using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Core.Feed;
using Cozy.Mobile.Core.Location;
using Cozy.Mobile.Tests.Fakes;
using Xunit;

public class FeedImagePolicyTests
{
  private const string PublicPath = "/media/artists/example/cover.jpg";
  private const string PrivatePath = "/api/v2/media/example/medium?version=1";
  private static CancellationToken Ct => TestContext.Current.CancellationToken;

  [Fact]
  public async Task Fresh_public_images_are_prefetched_once_and_reused_across_typed_clients()
  {
    using var handler = new ImageHandler();
    using var client = Client(handler);
    var cache = new PublicImageCache();
    var api = new CozyApi(client, cache);
    await api.PrefetchFeedImageAsync(PublicPath, Ct);
    using var stream = await new CozyApi(client, cache).OpenFeedImageAsync(PublicPath, Ct);
    Assert.Equal(7, stream.ReadByte());
    Assert.Equal([HttpMethod.Head, HttpMethod.Get], handler.Methods);
  }

  [Theory]
  [InlineData("private, no-store")]
  [InlineData("public, max-age=60, no-store")]
  [InlineData("public, max-age=60, no-cache")]
  [InlineData("public, max-age=0")]
  [InlineData("max-age=300")]
  public async Task Public_route_rechecks_headers_and_never_retains_ineligible_content(string policy)
  {
    using var handler = new ImageHandler { Policy = policy };
    using var client = Client(handler);
    var api = new CozyApi(client);
    await api.PrefetchFeedImageAsync(PublicPath, Ct);
    Assert.Equal([HttpMethod.Head], handler.Methods);
    using var first = await api.OpenFeedImageAsync(PublicPath, Ct);
    using var second = await api.OpenFeedImageAsync(PublicPath, Ct);
    Assert.Equal([HttpMethod.Head, HttpMethod.Get, HttpMethod.Get], handler.Methods);
    Assert.Equal(7, first.ReadByte());
  }

  [Fact]
  public async Task Private_feed_variants_never_prefetch_or_cache_and_external_urls_never_use_authenticated_handler()
  {
    using var handler = new ImageHandler();
    using var client = Client(handler);
    var api = new CozyApi(client);
    await api.PrefetchFeedImageAsync(PrivatePath, Ct);
    await api.PrefetchFeedImageAsync("https://outside.example/media/artists/a", Ct);
    await Assert.ThrowsAsync<ArgumentException>(() => api.OpenFeedImageAsync("https://outside.example/api/v2/media/a", Ct));
    Assert.Empty(handler.Methods);
    using var first = await api.OpenFeedImageAsync(PrivatePath, Ct);
    using var second = await api.OpenFeedImageAsync(PrivatePath, Ct);
    Assert.Equal([HttpMethod.Get, HttpMethod.Get], handler.Methods);
  }

  [Fact]
  public async Task Speculative_body_that_becomes_no_store_is_discarded_without_priming_cache()
  {
    using var handler = new ImageHandler { GetPolicy = "private, no-store" };
    using var client = Client(handler);
    var api = new CozyApi(client);
    await api.PrefetchFeedImageAsync(PublicPath, Ct);
    using var stream = await api.OpenFeedImageAsync(PublicPath, Ct);
    Assert.Equal([HttpMethod.Head, HttpMethod.Get, HttpMethod.Get], handler.Methods);
  }

  [Fact]
  public async Task Cancelled_prefetch_releases_slot_and_never_fetches_image_body()
  {
    using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
    var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    using var handler = new ImageHandler { BeforeSend = async ct => { reached.SetResult(); await Task.Delay(Timeout.Infinite, ct); } };
    using var client = Client(handler);
    var api = new CozyApi(client);
    var prefetch = api.PrefetchFeedImageAsync(PublicPath, cancel.Token);
    await reached.Task.WaitAsync(Ct); cancel.Cancel();
    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => prefetch);
    handler.BeforeSend = null;
    await api.PrefetchFeedImageAsync(PublicPath, Ct);
    Assert.Equal([HttpMethod.Head, HttpMethod.Head, HttpMethod.Get], handler.Methods);
  }

  [Fact]
  public async Task Reset_account_clears_location_search_saved_mode_rows_and_cancels_old_query()
  {
    var api = new FakeCozyApi();
    var author = PublicProfile.From(Guid.NewGuid(), "previous account", false, 0);
    var post = new PostDetails(Guid.NewGuid(), 1, author, "private", [], null, [], null, 0, 0, false, false, [], "Published");
    var result = ApiResult<CursorPage<PostDetails>>.Ok(new([post], "more", true));
    api.FeedPage = (_, _) => Task.FromResult(result);
    var timeline = new FeedTimeline(api, key => key) { Query = "private", Mode = "nearby", Nearby = new GeoPoint(10, 100) };
    await timeline.RefreshAsync();
    var stale = new TaskCompletionSource<ApiResult<CursorPage<PostDetails>>>();
    var previous = timeline.RequestLifetime;
    api.FeedPage = (_, _) => stale.Task;
    var old = timeline.LoadAsync(); timeline.Saved = true;
    timeline.ResetAccount();
    Assert.True(previous.IsCancellationRequested);
    Assert.Empty(timeline.Posts);
    Assert.Equal("", timeline.Query); Assert.Equal("all", timeline.Mode);
    Assert.Null(timeline.Nearby); Assert.False(timeline.Saved);
    stale.SetResult(result); await old;
    Assert.Empty(timeline.Posts); Assert.Equal("", timeline.Message);
  }

  private static HttpClient Client(HttpMessageHandler handler) => new(handler) { BaseAddress = new Uri("https://local.example") };

  private sealed class ImageHandler : HttpMessageHandler
  {
    internal string Policy { get; init; } = "public, max-age=90";
    internal string? GetPolicy { get; init; }
    internal List<HttpMethod> Methods { get; } = [];
    internal Func<CancellationToken, Task>? BeforeSend { get; set; }
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
      Methods.Add(request.Method);
      if (BeforeSend is not null) await BeforeSend(ct);
      var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([7, 8, 9]) };
      response.Headers.CacheControl = CacheControlHeaderValue.Parse(request.Method == HttpMethod.Get ? GetPolicy ?? Policy : Policy);
      response.Content.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
      return response;
    }
  }
}
