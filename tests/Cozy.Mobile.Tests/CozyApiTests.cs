namespace Cozy.Mobile.Tests;

using System.Net;
using System.Text;
using Cozy.Contracts.Features.Feed.GetFeed;
using Cozy.Contracts.Features.Gigs.GetVenueSchedule;
using Cozy.Contracts.Features.Radar.SearchRadar;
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
  public async Task Native_feed_preserves_opaque_cursor_and_response_pagination()
  {
    var api = CreateApi(request =>
    {
      Assert.Contains("cursor=a%2Bb%2Fc%3D", request.RequestUri!.OriginalString);
      Assert.Contains("latitude=13.75", request.RequestUri.OriginalString);
      Assert.Equal("/api/v2/feed", request.RequestUri.AbsolutePath);
      return Json(HttpStatusCode.OK, """{"success":true,"data":{"items":[],"nextCursor":"next/token=","hasMore":true}}""");
    });
    var result = await api.GetFeedPageAsync(new Cozy.Contracts.Features.Feed.V2.FeedQuery(Cursor: "a+b/c=", Latitude: 13.75), Token);
    Assert.True(result.Success);
    Assert.Equal("next/token=", result.Data!.NextCursor);
    Assert.True(result.Data.HasMore);
  }

  [Theory]
  [InlineData("/media/artists/venue/photo.jpg", "http://localhost/media/artists/venue/photo.jpg")]
  [InlineData("https://images.example.org/artist.png", "https://images.example.org/artist.png")]
  public async Task Radar_images_resolve_against_the_customer_api(string image, string expected)
  {
    var api = CreateApi(_ => Json(HttpStatusCode.OK, $$"""
      { "success": true, "data": { "events": [{ "artistImageUrl": "{{image}}" }],
        "nearbyVenues": [{ "featuredArtist": { "artistImageUrl": "{{image}}" } }] } }
      """));

    var result = await api.SearchRadarAsync(new SearchRadarQuery(13, 100, 5, null), Token);

    Assert.Equal(expected, Assert.Single(result.Data!.Events).ArtistImageUrl);
    Assert.Equal(expected, Assert.Single(result.Data.NearbyVenues!).FeaturedArtist!.ArtistImageUrl);
  }

  [Fact]
  public async Task Schedule_preserves_each_performers_photo_independently_of_the_gig_poster()
  {
    var api = CreateApi(_ => Json(HttpStatusCode.OK, """
      { "success": true, "data": { "gigs": [{ "imageUrl": "https://example.org/poster.jpg", "artists": [
        { "name": "First", "imageUrl": "/media/artists/first.jpg" },
        { "name": "Second", "imageUrl": "https://example.org/second.jpg" },
        { "name": "Third" }
      ] }] } }
      """));

    var result = await api.GetVenueScheduleAsync(new GetVenueScheduleQuery(Guid.NewGuid(), null, null), Token);

    var gig = Assert.Single(result.Data!.Gigs);
    Assert.Equal(new string?[] { "http://localhost/media/artists/first.jpg", "https://example.org/second.jpg", null },
      gig.Artists.Select(artist => artist.ImageUrl));
  }

  [Fact]
  public async Task Schedule_and_options_request_the_same_explicit_service_night()
  {
    var venue = Guid.NewGuid();
    var friday = new DateOnly(2026, 11, 27);
    var paths = new List<string>();
    var api = CreateApi(request =>
    {
      paths.Add(request.RequestUri!.PathAndQuery);
      return Json(HttpStatusCode.BadRequest, """{"success":false,"code":400}""");
    });
    await api.GetVenueScheduleAsync(new(venue, friday, friday), Token);
    await api.BookingOptionsAsync(venue, friday, 4, Token);
    await api.BookingCalendarAsync(venue, friday, Token);
    Assert.Equal($"/api/v1/venues/{venue}/schedule?from=2026-11-27&to=2026-11-27", paths[0]);
    Assert.Equal($"/api/v1/venues/{venue}/booking-options?serviceDate=2026-11-27&partySize=4", paths[1]);
    Assert.Equal($"/api/v1/venues/{venue}/booking-calendar?from=2026-11-27&to=2026-12-10", paths[2]);
  }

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
      { "success": false, "code": 1100, "message": "The requested venue was not found.", "data": null }
      """;

    var api = CreateApi(_ => Json(HttpStatusCode.NotFound, errorJson));

    var result = await api.GetFeedAsync(new GetFeedQuery(), Token);

    Assert.False(result.Success);
    Assert.Equal(1100, result.Code);
    Assert.Equal(404, result.HttpStatus);
    Assert.Equal("The requested venue was not found.", result.Message);
    Assert.Equal("ไม่พบร้านที่ระบุ", result.UserMessage);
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
