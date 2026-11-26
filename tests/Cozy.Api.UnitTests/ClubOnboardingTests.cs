namespace Cozy.Api.UnitTests;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cozy.Club.Api.Features.Identity;
using Cozy.Contracts.Club;
using Cozy.Contracts.Common;
using Cozy.Infrastructure.Features.Identity;
using Cozy.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

public sealed class ClubOnboardingTests
{
  private const string Register = "/api/v1/club/onboarding/register";
  private const string Login = "/api/v1/club/onboarding/login";
  private sealed class SessionClock : TimeProvider
  {
    public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
    public override DateTimeOffset GetUtcNow() => Now;
  }

  [Fact]
  public async Task Registration_rejects_invalid_or_missing_fields_before_saving()
  {
    var ct = TestContext.Current.CancellationToken;
    using var factory = new WebApplicationFactory<ClubAccountController>();
    using var client = factory.CreateClient();
    using var response = await client.PostAsJsonAsync(Register, new
    {
      email = "two@example.com,three@example.com",
      password = "short",
      confirmPassword = "different",
      venueName = new string('x', 161),
      venueType = "unknown",
      address = new string('x', 501),
      latitude = 91
    }, ct);
    Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    var envelope = await response.Content.ReadFromJsonAsync<ApiResponse<object>>(ct);
    Assert.False(envelope!.Success);
    Assert.NotNull(envelope.Errors);
    Assert.Equal(new[] { "address", "confirmPassword", "email", "latitude", "longitude", "password", "venueName", "venueType" },
      envelope.Errors.Keys.Order(StringComparer.Ordinal).ToArray());
  }

  [Fact]
  public async Task Registration_login_and_membership_use_one_owner_and_one_venue()
  {
    var ct = TestContext.Current.CancellationToken;
    var connection = Environment.GetEnvironmentVariable("COZY_TEST_POSTGRES");
    Assert.SkipWhen(string.IsNullOrWhiteSpace(connection), "Set COZY_TEST_POSTGRES for this database test.");
    var cs = new NpgsqlConnectionStringBuilder(connection) { Database = $"cozy_onboarding_{Guid.NewGuid():N}" }.ConnectionString;
    await using var db = new CozyDbContext(new DbContextOptionsBuilder<CozyDbContext>().UseNpgsql(cs).Options);
    try
    {
      await db.Database.MigrateAsync(ct);
      var clock = new SessionClock();
      using var factory = new WebApplicationFactory<ClubAccountController>().WithWebHostBuilder(builder =>
        builder.UseEnvironment("Production").UseSetting("ConnectionStrings:Cozy", cs).ConfigureTestServices(services =>
        {
          services.AddDataProtection().UseEphemeralDataProtectionProvider();
          services.AddSingleton<TimeProvider>(clock);
          services.PostConfigure<BearerTokenOptions>(ClubLocalTokens.Scheme, options => options.TimeProvider = clock);
        }));
      using var client = factory.CreateClient();
      var registration = new
      {
        email = " Owner@Example.com ",
        password = "abcdefgh",
        confirmPassword = "abcdefgh",
        venueName = " Late Venue ",
        venueType = "live-music",
        address = new string('x', 500),
        latitude = 0d,
        longitude = -180d
      };
      var responses = await Task.WhenAll(client.PostAsJsonAsync(Register, registration, ct),
        client.PostAsJsonAsync(Register, registration with { email = "owner@EXAMPLE.com" }, ct));
      using var created = Assert.Single(responses, r => r.IsSuccessStatusCode);
      using var duplicate = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Conflict);
      var ids = (await created.Content.ReadFromJsonAsync<ApiResponse<OnboardingCreated>>(ct))!.Data!;
      var account = await db.Set<ClubCredential>().AsNoTracking().SingleAsync(ct);
      Assert.Equal(ids.OwnerId, account.Id);
      Assert.Equal("OWNER@EXAMPLE.COM", account.NormalizedEmail);
      Assert.NotEqual(registration.password, account.PasswordHash);
      var venue = await db.Venues.AsNoTracking().SingleAsync(ct);
      Assert.Equal(ids.VenueId, venue.Id.Value);
      Assert.Equal(ids.OwnerId, venue.OwnerUserId);
      Assert.Equal("Late Venue", venue.Name);
      Assert.Equal("live-music", venue.VenueType);
      Assert.Equal(registration.address, venue.AddressLine);
      Assert.Equal((registration.latitude, registration.longitude), (venue.Latitude, venue.Longitude));
      Assert.Empty(venue.GenreIds);

      using var badLogin = await client.PostAsJsonAsync(Login, new { email = "owner@example.com", password = "wrong-password" }, ct);
      Assert.Equal(HttpStatusCode.Unauthorized, badLogin.StatusCode);
      using var login = await client.PostAsJsonAsync(Login, new { email = "owner@example.com", registration.password }, ct);
      login.EnsureSuccessStatusCode();
      var session = (await login.Content.ReadFromJsonAsync<ApiResponse<OnboardingSession>>(ct))!.Data!;
      Assert.InRange(session.ExpiresAt, clock.Now.AddMinutes(1), clock.Now.AddHours(1));
      client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
      var me = await client.GetFromJsonAsync<ApiResponse<ClubAccount>>(ClubAccount.Route, ct);
      Assert.Equal((ids.OwnerId, "Store"), (me!.Data!.Id, me.Data.Role));
      Assert.Equal(account.Email, me.Data.Email);
      var venues = await client.GetFromJsonAsync<ApiResponse<ClubVenueSummary[]>>("/api/v1/club/venues/mine", ct);
      Assert.Equal(ids.VenueId, Assert.Single(venues!.Data!).Id);
      var permissions = await client.GetFromJsonAsync<ApiResponse<ClubPermission[]>>(
        $"/api/v1/club/venues/{ids.VenueId}/permissions/me", ct);
      Assert.Contains(ClubPermission.StaffManage, permissions!.Data!);
      await VerifyOwnerFloorPlans(client, ids.VenueId, ct);
      using var forbidden = await client.GetAsync($"/api/v1/club/venues/{Guid.NewGuid()}/permissions/me", ct);
      Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
      client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "x" + session.AccessToken);
      using var tampered = await client.GetAsync(ClubAccount.Route, ct);
      Assert.Equal(HttpStatusCode.Unauthorized, tampered.StatusCode);
      clock.Now = session.ExpiresAt.AddSeconds(1);
      client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
      using var expired = await client.GetAsync(ClubAccount.Route, ct);
      Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);
    }
    finally
    {
      await db.Database.EnsureDeletedAsync(CancellationToken.None);
    }
  }

  private static async Task VerifyOwnerFloorPlans(HttpClient client, Guid venue, CancellationToken ct)
  {
    var path = $"/api/v1/club/venues/{venue}/floor-plans";
    Assert.Empty((await client.GetFromJsonAsync<ApiResponse<FloorPlanDetails[]>>(path, ct))!.Data!);
    var input = new FloorPlanDetails(Guid.NewGuid(), "Terrace",
      [new(5, "T1"), new(48, "Main stage") { Kind = "stage", X = 140, Y = 34, DisplayWidth = 620, DisplayHeight = 68 }], 0);
    using var save = await client.PutAsJsonAsync($"{path}/{input.Id}", input, ct);
    save.EnsureSuccessStatusCode();
    var stored = Assert.Single((await client.GetFromJsonAsync<ApiResponse<FloorPlanDetails[]>>(path, ct))!.Data!);
    Assert.Equal(input.Tables, stored.Tables.Select(t => t with { ObjectId = null, TableId = null }).ToArray());
    Assert.All(stored.Tables, t => Assert.NotNull(t.ObjectId));
    Assert.NotNull(stored.Tables[0].TableId);
    Assert.Null(stored.Tables[1].TableId);
    Assert.NotNull(stored.PlanRevisionId);
    Assert.Equal(1, stored.Version);
    using var stale = await client.PutAsJsonAsync($"{path}/{input.Id}", input, ct);
    Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
    using var invalid = await client.PutAsJsonAsync($"{path}/{input.Id}", stored with { Tables = [new(0, "A"), new(0, "B")] }, ct);
    Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    using var outside = await client.PutAsJsonAsync($"{path}/{input.Id}",
      stored with { Tables = [new(8, "Stage") { Kind = "stage", X = 800, Y = 75 }] }, ct);
    Assert.Equal(HttpStatusCode.BadRequest, outside.StatusCode);
    foreach (var bad in new[]
    {
      stored.Tables[1] with { DisplayHeight = null }, stored.Tables[1] with { DisplayWidth = 0 },
      stored.Tables[1] with { DisplayHeight = -1 }, stored.Tables[1] with { DisplayWidth = 901 },
      stored.Tables[1] with { DisplayHeight = 611 }, stored.Tables[1] with { X = 281 },
      stored.Tables[1] with { Y = 543 }, stored.Tables[1] with { X = null, Y = null }
    })
    {
      using var invalidSize = await client.PutAsJsonAsync($"{path}/{input.Id}", stored with { Tables = [bad] }, ct);
      Assert.Equal(HttpStatusCode.BadRequest, invalidSize.StatusCode);
    }
    var other = $"/api/v1/club/venues/{Guid.NewGuid()}/floor-plans";
    using var deniedRead = await client.GetAsync(other, ct);
    using var deniedWrite = await client.PutAsJsonAsync($"{other}/{input.Id}", input, ct);
    Assert.Equal(HttpStatusCode.Forbidden, deniedRead.StatusCode);
    Assert.Equal(HttpStatusCode.Forbidden, deniedWrite.StatusCode);
  }
}
