namespace Cozy.Mobile.Tests;

using System.Net;
using System.Security.Cryptography;
using System.Text;
using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Core.Feed;
using Cozy.Contracts.Features.Feed.V2;
using Cozy.Mobile.Tests.Fakes;
using Xunit;

public sealed class NativeFeedTests
{
  [Fact]
  public async Task Legacy_draft_and_upload_keys_survive_account_scoped_journal_migration()
  {
    var root = Directory.CreateTempSubdirectory("cozy-feed-");
    try
    {
      var sub = Guid.NewGuid().ToString();
      var jwt = "h." + Convert.ToBase64String(Encoding.UTF8.GetBytes("{\"sub\":\"" + sub + "\"}")) + ".s";
      var directory = Path.Combine(root.FullName, "feed", Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sub)))[..24]);
      Directory.CreateDirectory(directory);
      var path = Path.Combine(directory, "draft.json");
      var ct = TestContext.Current.CancellationToken;
      await File.WriteAllTextAsync(path, """{"text":"draft","key":"existing-key","mentions":[],"photos":[{"id":"123","status":"Pending"}],"busy":true}""", ct);
      var store = new FeedDraftStore(root.FullName, jwt);
      var draft = await store.LoadAsync<FeedDraft>("draft", ct);
      Assert.Equal("existing-key", draft!.Key);
      Assert.Equal("123", Assert.Single(draft.Photos).Id);
      draft.Text = "edited"; await store.SaveAsync("draft", draft, ct);
      Assert.Equal("edited", (await store.LoadAsync<FeedDraft>("draft", ct))!.Text);
      await File.WriteAllTextAsync(path, "{broken", ct);
      Assert.Equal("draft", (await store.LoadAsync<FeedDraft>("draft", ct))!.Text);
      Assert.Null(await new FeedDraftStore(root.FullName, null).LoadAsync<FeedDraft>("draft", ct));
    }
    finally { root.Delete(true); }
  }

  [Fact]
  public async Task Publishing_preserves_idempotency_key_and_streamed_upload_accepts_no_content()
  {
    using var handler = new FeedHandler();
    using var client = new HttpClient(handler) { BaseAddress = new Uri("http://localhost") };
    var api = new CozyApi(client);
    var ct = TestContext.Current.CancellationToken;
    var id = Guid.NewGuid();
    var result = await api.PublishFeedPostAsync(new("hello", null, [id], []), "durable-key", ct);
    Assert.Equal("Published", result.Data!.Status);
    Assert.Equal("durable-key", handler.Key);
    Assert.Contains(id.ToString(), handler.Body);
    using var stream = new MemoryStream([7, 8, 9]);
    var upload = await api.UploadFeedMediaAsync(id, new StreamContent(stream), ct);
    Assert.True(upload.Success && upload.Data);
    Assert.Equal("/api/v2/media/uploads/" + id + "/content", handler.Path);
    Assert.Equal(new byte[] { 7, 8, 9 }, handler.Bytes);
  }

  [Fact]
  public async Task Changing_search_ignores_late_results_and_overlapping_thresholds_do_not_duplicate_posts()
  {
    var api = new FakeCozyApi();
    var stale = new TaskCompletionSource<ApiResult<CursorPage<PostDetails>>>();
    var author = PublicProfile.From(Guid.NewGuid(), "Cozy member", false, 0);
    var post = new PostDetails(Guid.NewGuid(), 1, author, "new", [], null, [], null, 0, 0, false, false, [], "Published");
    var calls = 0;
    api.FeedPage = (q, _) =>
    {
      calls++;
      if (q.Q == "old") return stale.Task;
      return Task.FromResult(ApiResult<CursorPage<PostDetails>>.Ok(new([post], q.Cursor is null ? "next" : null, q.Cursor is null)));
    };
    var model = new FeedTimeline(api, key => key) { Query = "old" };
    var first = model.RefreshAsync();
    await model.LoadAsync();
    Assert.Equal(1, calls);
    model.Query = "new"; await model.RefreshAsync();
    stale.SetResult(ApiResult<CursorPage<PostDetails>>.Ok(new([post with { Id = Guid.NewGuid(), Text = "old" }], null, false)));
    await first;
    await model.LoadAsync(); await model.LoadAsync();
    Assert.Equal(3, calls);
    Assert.Equal(post, Assert.Single(model.Posts));
    Assert.Equal("CaughtUp", model.Message);
  }

  private sealed class FeedHandler : HttpMessageHandler
  {
    public string? Key, Body, Path;
    public byte[]? Bytes;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
      Path = request.RequestUri!.AbsolutePath;
      if (request.Method == HttpMethod.Put)
      {
        Bytes = await request.Content!.ReadAsByteArrayAsync(ct);
        return new(HttpStatusCode.NoContent);
      }
      Key = request.Headers.GetValues("Idempotency-Key").Single();
      Body = await request.Content!.ReadAsStringAsync(ct);
      return new(HttpStatusCode.Created) { Content = new StringContent("""{"success":true,"data":{"postId":"00000000-0000-0000-0000-000000000001","status":"Published","version":1,"failedMediaIds":[],"retryable":false}}""", Encoding.UTF8, "application/json") };
    }
  }
}
