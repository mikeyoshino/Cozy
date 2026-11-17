namespace Cozy.Mobile.Tests;

using System.Net;
using System.Text;
using Cozy.Contracts.Features.Feed.GetFeed;
using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Core.Auth;
using Xunit;

public sealed class CozyApiTests
{
  private const string FeedJson = """
    {
      "success": true,
      "data": {
        "page": 1,
        "pageSize": 20,
        "posts": [
          { "id": "5f1b1c1e-0000-0000-0000-000000000001", "authorUserId": "5f1b1c1e-0000-0000-0000-000000000002",
            "venueId": null, "text": "Indie Night", "mediaUrl": null, "likeCount": 3,
            "createdAt": "2026-11-17T07:13:08+00:00" }
        ]
      }
    }
    """;

  private static CancellationToken Token => TestContext.Current.CancellationToken;

  [Fact]
  public async Task Success_envelope_is_unwrapped_into_the_response()
  {
    var api = CreateApi(_ => Json(HttpStatusCode.OK, FeedJson));

    var result = await api.GetFeedAsync(new GetFeedQuery(), Token);

    Assert.True(result.Success);
    var post = Assert.Single(result.Data!.Posts);
    Assert.Equal("Indie Night", post.Text);
  }

  [Fact]
  public async Task Error_envelope_exposes_the_business_code()
  {
    const string errorJson = """
      { "success": false, "code": 1100, "message": "venue not found", "data": null }
      """;

    var api = CreateApi(_ => Json(HttpStatusCode.NotFound, errorJson));

    var result = await api.GetFeedAsync(new GetFeedQuery(), Token);

    Assert.False(result.Success);
    Assert.Equal(1100, result.Code);
    Assert.Equal("venue not found", result.Message);
  }

  [Fact]
  public async Task Bearer_token_is_attached_when_signed_in()
  {
    var store = new InMemoryAuthStore();
    await store.SetTokenAsync("token-123");
    HttpRequestMessage? captured = null;

    var api = CreateApi(
      request =>
      {
        captured = request;
        return Json(HttpStatusCode.OK, FeedJson);
      },
      store);

    await api.GetFeedAsync(new GetFeedQuery(), Token);

    Assert.Equal("Bearer", captured!.Headers.Authorization!.Scheme);
    Assert.Equal("token-123", captured.Headers.Authorization.Parameter);
  }

  [Fact]
  public async Task Non_json_error_response_fails_with_the_http_status()
  {
    var api = CreateApi(_ => new HttpResponseMessage(HttpStatusCode.BadGateway)
    {
      Content = new StringContent("<html>bad gateway</html>", Encoding.UTF8, "text/html")
    });

    var result = await api.GetFeedAsync(new GetFeedQuery(), Token);

    Assert.False(result.Success);
    Assert.Equal(502, result.Code);
  }

  [Fact]
  public async Task Unauthorized_clears_the_stored_token()
  {
    var store = new InMemoryAuthStore();
    await store.SetTokenAsync("expired");
    var api = CreateApi(
      _ => Json(HttpStatusCode.Unauthorized, """{ "success": false, "code": 101, "message": "unauthorized", "data": null }"""),
      store);

    await api.GetMeAsync(Token);

    Assert.Null(await store.GetTokenAsync());
  }

  private static CozyApi CreateApi(Func<HttpRequestMessage, HttpResponseMessage> respond, IAuthStore? store = null)
  {
    var handler = new BearerTokenHandler(store ?? new InMemoryAuthStore())
    {
      InnerHandler = new StubHandler(respond)
    };

    return new CozyApi(new HttpClient(handler) { BaseAddress = new Uri("http://localhost") });
  }

  private static HttpResponseMessage Json(HttpStatusCode status, string json) => new(status)
  {
    Content = new StringContent(json, Encoding.UTF8, "application/json")
  };

  private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
  {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
      Task.FromResult(respond(request));
  }
}
