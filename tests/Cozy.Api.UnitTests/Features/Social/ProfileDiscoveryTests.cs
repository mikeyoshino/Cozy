namespace Cozy.Api.UnitTests.Features.Social;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Collections.Concurrent;
using System.Data.Common;
using System.Text.Json;
using Cozy.Api.Features.Identity;
using Cozy.Api.UnitTests.Features.Identity;
using Cozy.Application.Abstractions;
using Cozy.Application.Features.Profiles;
using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Identity;
using Cozy.Contracts.Features.Profiles;
using Cozy.Domain.Features.Chat;
using Cozy.Domain.Features.Genres;
using Cozy.Domain.Features.Identity;
using Cozy.Domain.Features.Media;
using Cozy.Domain.Features.Profiles;
using Cozy.Infrastructure.Persistence;
using Cozy.Contracts.Features.Profiles.DiscoverProfiles;
using Cozy.Contracts.Features.Profiles.GetPublicProfile;
using MediatR;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using Xunit;

public sealed class ProfileDiscoveryTests(ITestOutputHelper output)
{
  private static CancellationToken Ct => TestContext.Current.CancellationToken;
  private const string DiscoverRoute = "api/v1/profiles/discover";

  [Fact]
  public async Task Discovery_excludes_self_and_both_block_directions_and_ranks_real_shared_genres()
  {
    await using var fixture = await Fixture.Create();
    var page = await fixture.Discover();
    Assert.Equal(fixture.Expected, page.Items.Select(item => item.UserId));
    Assert.Equal([2, 1, 1, 1], page.Items.Select(item => item.SharedGenres.Length));
    Assert.Equal(fixture.Genres.Select(genre => genre.Id.Value).Order(),
      page.Items[0].SharedGenres.Select(genre => genre.Id).Order());
    foreach (var genre in page.Items.SelectMany(item => item.SharedGenres))
    {
      var actual = Assert.Single(fixture.Genres, candidate => candidate.Id.Value == genre.Id);
      Assert.Equal(actual.Slug, genre.Slug);
      Assert.Equal(actual.Name, genre.Name);
    }
    Assert.Null(page.NextCursor);
  }

  [Theory]
  [InlineData(1)]
  [InlineData(2)]
  [InlineData(3)]
  public async Task Keyset_pages_are_bounded_without_duplicates_or_skips_and_continue_from_last_returned(int limit)
  {
    await using var fixture = await Fixture.Create();
    var found = new List<Guid>();
    string? cursor = null;
    do
    {
      var page = await fixture.Discover(limit, cursor);
      Assert.InRange(page.Items.Length, 1, limit);
      found.AddRange(page.Items.Select(item => item.UserId));
      cursor = page.NextCursor;
      if (cursor is not null)
      {
        Assert.InRange(cursor.Length, 1, 1024);
        Assert.DoesNotContain(fixture.Actor.Id.Value.ToString(), cursor);
      }
    } while (cursor is not null && found.Count <= fixture.Expected.Length);
    Assert.Null(cursor);
    Assert.Equal(fixture.Expected, found);
    Assert.Equal(found.Count, found.Distinct().Count());
  }

  [Theory]
  [InlineData("outgoing", true)]
  [InlineData("incoming", true)]
  [InlineData("deleted", true)]
  [InlineData("outgoing", false)]
  public async Task Discovery_continues_after_last_scanned_candidate_when_hydration_filters_people(
    string change, bool filterAll)
  {
    var commands = new Commands(gateHydration: true);
    await using var fixture = await Fixture.Create(commands: commands);
    var discovery = fixture.Discover(2);
    try
    {
      await commands.HydrationEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
      await using var writer = fixture.Database.Open();
      var targets = fixture.Users.Skip(filterAll ? 1 : 2).Take(filterAll ? 2 : 1).ToArray();
      if (change == "deleted")
      {
        var ids = targets.Select(user => user.Id).ToArray();
        Assert.Equal(targets.Length, await writer.Users.Where(user => ids.Contains(user.Id)).ExecuteDeleteAsync(Ct));
      }
      else
      {
        writer.UserBlocks.AddRange(targets.Select(target => change == "outgoing"
          ? UserBlock.Create(fixture.Actor.Id, target.Id)
          : UserBlock.Create(target.Id, fixture.Actor.Id)));
        await writer.SaveChangesAsync(Ct);
      }
    }
    finally
    {
      commands.ReleaseHydration.TrySetResult();
    }

    var page = await discovery;
    Assert.Equal(filterAll ? [] : fixture.Expected.Take(1).ToArray(), page.Items.Select(item => item.UserId));
    Assert.NotNull(page.NextCursor);
    using var scope = fixture.Host.Services.CreateScope();
    Assert.Equal(new DiscoveryKey(1, fixture.Expected[1]),
      scope.ServiceProvider.GetRequiredService<IProfileDiscoveryCursor>()
        .Unprotect(page.NextCursor, fixture.Actor.Id.Value, 1));
    var next = await fixture.Discover(2, page.NextCursor);
    Assert.Equal(fixture.Expected.Skip(2), next.Items.Select(item => item.UserId));
    Assert.Null(next.NextCursor);
  }

  [Fact]
  public async Task Discovery_omits_candidates_whose_preferences_stop_matching_before_hydration()
  {
    var commands = new Commands(gateHydration: true);
    await using var fixture = await Fixture.Create(commands: commands);
    var target = fixture.Users[1];
    var discovery = fixture.Discover(2);
    try
    {
      await commands.HydrationEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
      await using var writer = fixture.Database.Open();
      Assert.Equal(2, await writer.UserGenres.Where(preference => preference.UserId == target.Id)
        .ExecuteDeleteAsync(Ct));
    }
    finally
    {
      commands.ReleaseHydration.TrySetResult();
    }

    var page = await discovery;
    Assert.Equal(fixture.Expected.Skip(1).Take(1), page.Items.Select(item => item.UserId));
    Assert.All(page.Items, item => Assert.NotEmpty(item.SharedGenres));
    Assert.NotNull(page.NextCursor);
    var next = await fixture.Discover(2, page.NextCursor);
    Assert.Equal(fixture.Expected.Skip(2), next.Items.Select(item => item.UserId));
    Assert.Null(next.NextCursor);

    using var response = await fixture.Client.GetAsync(PublicRoute(target.Id.Value), Ct);
    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    var profile = (await response.Content.ReadFromJsonAsync<ApiResponse<PublicProfileDto>>(Ct))!.Data!;
    Assert.Empty(profile.SharedGenres);
  }

  [Fact]
  public async Task No_preferences_returns_empty_real_results_without_default_people()
  {
    await using var fixture = await Fixture.Create();
    fixture.Authenticate(fixture.Unrelated);
    var page = await fixture.Discover();
    Assert.Empty(page.Items);
    Assert.Null(page.NextCursor);
  }

  [Fact]
  public async Task Public_projection_uses_identity_name_date_only_display_age_and_no_private_uploads_or_credentials()
  {
    await using var fixture = await Fixture.Create();
    var target = fixture.Users[1];
    using var response = await fixture.Client.GetAsync(PublicRoute(target.Id.Value), Ct);
    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    var body = await response.Content.ReadAsStringAsync(Ct);
    var profile = (await response.Content.ReadFromJsonAsync<ApiResponse<PublicProfileDto>>(Ct))!.Data!;
    Assert.Equal(target.DisplayName, profile.DisplayName);
    Assert.Equal("Real bio", profile.Bio);
    Assert.Equal(17, profile.SelfDeclaredAge);
    Assert.Null(profile.AvatarMediaId);
    Assert.Empty(profile.PublicPhotoIds);
    using var json = JsonDocument.Parse(body);
    Assert.Equal(new[] { "avatarMediaId", "bio", "displayName", "favoriteArtists", "publicPhotoIds", "selfDeclaredAge", "sharedGenres", "userId" },
      json.RootElement.GetProperty("data").EnumerateObject().Select(property => property.Name).Order());
    foreach (var secret in new[] { "2008-12-01", target.Email!, target.PasswordHash!, "+66812345678" })
      Assert.DoesNotContain(secret, body);
    var discovery = await fixture.Discover();
    foreach (var item in discovery.Items)
    {
      Assert.Null(item.AvatarMediaId);
      Assert.Empty(item.PublicPhotoIds);
      Assert.DoesNotContain("2008-12-01", JsonSerializer.Serialize(item));
    }
    var legacy = Assert.Single(discovery.Items, item => item.UserId == fixture.Users[4].Id.Value);
    Assert.Equal(fixture.Users[4].DisplayName, legacy.DisplayName);
    Assert.Equal("", legacy.Bio);
    Assert.Null(legacy.SelfDeclaredAge);
  }

  [Theory]
  [InlineData("unknown")]
  [InlineData("outgoing")]
  [InlineData("incoming")]
  public async Task Unknown_and_blocked_public_targets_use_existing_not_found_envelope(string kind)
  {
    await using var fixture = await Fixture.Create();
    var id = kind switch
    {
      "outgoing" => fixture.Users[5].Id.Value,
      "incoming" => fixture.Users[6].Id.Value,
      _ => Guid.NewGuid()
    };
    using var response = await fixture.Client.GetAsync(PublicRoute(id), Ct);
    Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    var envelope = (await response.Content.ReadFromJsonAsync<ApiResponse<PublicProfileDto>>(Ct))!;
    Assert.False(envelope.Success);
    Assert.Equal((int)IdentityErrorCode.UserNotFound, envelope.Code);
    Assert.Null(envelope.Data);
  }

  [Fact]
  public async Task Known_public_target_without_shared_preferences_has_an_empty_explanation()
  {
    await using var fixture = await Fixture.Create();
    fixture.Authenticate(fixture.Unrelated);
    using var response = await fixture.Client.GetAsync(PublicRoute(fixture.Users[1].Id.Value), Ct);
    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    var profile = (await response.Content.ReadFromJsonAsync<ApiResponse<PublicProfileDto>>(Ct))!.Data!;
    Assert.Empty(profile.SharedGenres);
  }

  [Theory]
  [InlineData(0)]
  [InlineData(-1)]
  [InlineData(101)]
  [InlineData(int.MaxValue)]
  public async Task Invalid_limits_are_validation_errors(int limit)
  {
    await using var fixture = await Fixture.Create();
    using var response = await fixture.Client.GetAsync($"{DiscoverRoute}?limit={limit}", Ct);
    await AssertValidation(response);
  }

  [Theory]
  [InlineData("malformed")]
  [InlineData("empty")]
  [InlineData("oversized")]
  [InlineData("tampered")]
  [InlineData("foreign")]
  [InlineData("stale")]
  public async Task Invalid_tampered_foreign_and_stale_cursors_are_explicit_validation_errors(string kind)
  {
    await using var fixture = await Fixture.Create();
    var cursor = (await fixture.Discover(1)).NextCursor!;
    switch (kind)
    {
      case "malformed": cursor = "not-a-cursor"; break;
      case "empty": cursor = ""; break;
      case "oversized": cursor = new string('a', 1025); break;
      case "tampered": cursor = (cursor[0] == 'A' ? "B" : "A") + cursor[1..]; break;
      case "foreign": fixture.Authenticate(fixture.Users[2]); break;
      case "stale":
        using (var update = await fixture.Client.PutAsJsonAsync("api/v1/me/profile", new
        {
          displayName = fixture.Actor.DisplayName, bio = "Updated", birthDate = (string?)null,
          genreIds = new[] { fixture.Genres[1].Id.Value }, expectedVersion = 1
        }, Ct))
          Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        break;
    }
    using var response = await fixture.Client.GetAsync(
      $"{DiscoverRoute}?limit=1&cursor={Uri.EscapeDataString(cursor)}", Ct);
    await AssertValidation(response);
  }

  [Theory]
  [InlineData("0")]
  [InlineData("-1")]
  [InlineData("3")]
  [InlineData("2147483648")]
  [InlineData("not-an-integer")]
  [InlineData("empty-guid")]
  [InlineData("missing-field")]
  [InlineData("extra-field")]
  [InlineData("negative-version")]
  public async Task Even_protected_cursor_payloads_require_valid_bounded_fields(string kind)
  {
    await using var fixture = await Fixture.Create();
    var payload = $"{fixture.Actor.Id.Value:N}|1|{kind}|{fixture.Expected[0]:N}";
    if (kind == "empty-guid") payload = $"{fixture.Actor.Id.Value:N}|1|2|{Guid.Empty:N}";
    if (kind == "missing-field") payload = $"{fixture.Actor.Id.Value:N}|1|2";
    if (kind == "extra-field") payload = $"{fixture.Actor.Id.Value:N}|1|2|{fixture.Expected[0]:N}|extra";
    if (kind == "negative-version") payload = $"{fixture.Actor.Id.Value:N}|-1|2|{fixture.Expected[0]:N}";
    var cursor = fixture.Host.Services.GetRequiredService<IDataProtectionProvider>()
      .CreateProtector("social.discovery.v1").Protect(payload);
    using var response = await fixture.Client.GetAsync(
      $"{DiscoverRoute}?cursor={Uri.EscapeDataString(cursor)}", Ct);
    await AssertValidation(response);
  }

  [Fact]
  public async Task Empty_public_id_is_a_validation_error()
  {
    await using var fixture = await Fixture.Create();
    using var response = await fixture.Client.GetAsync(PublicRoute(Guid.Empty), Ct);
    await AssertValidation(response);
  }

  [Fact]
  public async Task Anonymous_and_empty_identity_callers_cannot_discover_or_read_public_profiles()
  {
    await using var fixture = await Fixture.Create();
    fixture.Client.DefaultRequestHeaders.Authorization = null;
    foreach (var route in new[] { DiscoverRoute, PublicRoute(fixture.Expected[0]) })
    {
      using var response = await fixture.Client.GetAsync(route, Ct);
      Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
      Assert.Equal((int)CommonErrorCode.Unauthorized,
        (await response.Content.ReadFromJsonAsync<ApiResponse<object>>(Ct))!.Code);
    }
  }

  [Fact]
  public async Task Query_actor_override_is_ignored_and_latest_preferences_are_used_on_new_requests()
  {
    await using var fixture = await Fixture.Create();
    using var response = await fixture.Client.GetAsync($"{DiscoverRoute}?actor={fixture.Users[5].Id.Value}", Ct);
    Assert.Equal(fixture.Expected,
      (await response.Content.ReadFromJsonAsync<ApiResponse<DiscoveryPage>>(Ct))!.Data!.Items.Select(item => item.UserId));
    using var updated = await fixture.Client.PutAsJsonAsync("api/v1/me/profile", new
    {
      displayName = fixture.Actor.DisplayName, bio = "", birthDate = (string?)null,
      genreIds = new[] { fixture.Genres[1].Id.Value }, expectedVersion = 1
    }, Ct);
    Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
    var page = await fixture.Discover();
    Assert.Equal([fixture.Expected[0]], page.Items.Select(item => item.UserId));
    Assert.Equal([fixture.Genres[1].Id.Value], page.Items.Single().SharedGenres.Select(genre => genre.Id));
  }

  [Fact]
  public void Query_contract_paths_encode_cursor_query_values_and_use_matching_route_names()
  {
    var query = new DiscoverProfilesQuery("a+b/c?d=e&f", 100);
    Assert.Equal("api/v1/profiles/discover?limit=100&cursor=a%2Bb%2Fc%3Fd%3De%26f", query.Path);
    Assert.Equal("api/v1/profiles/discover?limit=30", new DiscoverProfilesQuery().Path);
    Assert.Equal(PublicRoute(Guid.Empty), new GetPublicProfileQuery(Guid.Empty).Path);
    Assert.Equal("profiles.discover", DiscoverProfilesQuery.RouteName);
    Assert.Equal("profiles.get-public", GetPublicProfileQuery.RouteName);
    Assert.Null(typeof(DiscoverProfilesQuery).GetProperty("Actor"));
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task Authenticated_but_empty_or_missing_current_identity_uses_existing_errors(bool missingAccount)
  {
    var caller = new Caller(missingAccount ? Guid.NewGuid() : Guid.Empty, true);
    await using var fixture = await Fixture.Create(caller);
    foreach (var route in new[] { DiscoverRoute, PublicRoute(fixture.Expected[0]) })
    {
      using var response = await fixture.Client.GetAsync(route, Ct);
      Assert.Equal(missingAccount ? HttpStatusCode.NotFound : HttpStatusCode.Unauthorized, response.StatusCode);
      Assert.Equal(missingAccount ? (int)IdentityErrorCode.UserNotFound : (int)CommonErrorCode.Unauthorized,
        (await response.Content.ReadFromJsonAsync<ApiResponse<object>>(Ct))!.Code);
    }
  }

  [Fact]
  public async Task Discovery_and_own_updates_share_the_canonical_profile_lock_and_cursor_version()
  {
    var commands = new Commands(gateRanking: true);
    await using var fixture = await Fixture.Create(commands: commands);
    var discovery = fixture.Discover(1);
    await commands.RankingEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
    try
    {
      var update = fixture.Client.PutAsJsonAsync("api/v1/me/profile", new
      {
        displayName = fixture.Actor.DisplayName, bio = "Updated", birthDate = (string?)null,
        genreIds = new[] { fixture.Genres[1].Id.Value }, expectedVersion = 1
      }, Ct);
      await using var observer = fixture.Database.Open();
      using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
      timeout.CancelAfter(TimeSpan.FromSeconds(10));
      while (await observer.Database.SqlQueryRaw<int>(
        """SELECT count(*)::int AS "Value" FROM pg_stat_activity WHERE datname = current_database() AND wait_event = 'advisory'""")
        .SingleAsync(timeout.Token) == 0)
        await Task.Delay(25, timeout.Token);
      Assert.False(update.IsCompleted);
      commands.ReleaseRanking.TrySetResult();
      var page = await discovery;
      Assert.Equal(2, page.Items.Single().SharedGenres.Length);
      using var updated = await update;
      Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
      using var stale = await fixture.Client.GetAsync(
        $"{DiscoverRoute}?cursor={Uri.EscapeDataString(page.NextCursor!)}", Ct);
      await AssertValidation(stale);
    }
    finally
    {
      commands.ReleaseRanking.TrySetResult();
    }
  }

  [Fact]
  public async Task Cancellation_propagates_while_waiting_for_a_profile_lock()
  {
    await using var fixture = await Fixture.Create(useFixtureCaller: true);
    await using var owner = fixture.Database.Open();
    await using var transaction = await owner.Database.BeginTransactionAsync(Ct);
    await owner.Database.ExecuteSqlInterpolatedAsync(
      $"SELECT pg_advisory_xact_lock(hashtextextended({"profile:" + fixture.Actor.Id.Value.ToString("N")}, {20261127L}))", Ct);
    using var scope = fixture.Host.Services.CreateScope();
    using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
    cancellation.CancelAfter(TimeSpan.FromSeconds(1));
    await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
      scope.ServiceProvider.GetRequiredService<ISender>().Send(new DiscoverProfilesQuery(), cancellation.Token));
  }

  [Fact]
  public async Task Generated_fixture_explain_and_hydration_use_bounded_pages_and_existing_reverse_indices()
  {
    var commands = new Commands();
    await using var fixture = await Fixture.Create(commands: commands);
    await using var db = fixture.Database.Open();
    await db.Database.ExecuteSqlRawAsync("""
      INSERT INTO users (id, phone_number, display_name, role, is_verified, created_at)
      SELECT md5('task4-fixture-' || n)::uuid, '+669' || lpad(n::text, 9, '0'),
        'Generated fixture', 0, false, now()
      FROM generate_series(1, 2000) n;
      """, Ct);
    await db.Database.ExecuteSqlInterpolatedAsync($"""
      INSERT INTO user_genres (user_id, genre_id)
      SELECT md5('task4-fixture-' || n)::uuid, {fixture.Genres[0].Id.Value}
      FROM generate_series(1, 1200) n;
      INSERT INTO user_genres (user_id, genre_id)
      SELECT md5('task4-fixture-' || n)::uuid, {fixture.Genres[1].Id.Value}
      FROM generate_series(1, 400) n;
      INSERT INTO user_blocks (blocker_id, blocked_id)
      SELECT {fixture.Actor.Id.Value}, md5('task4-fixture-' || n)::uuid
      FROM generate_series(1, 50) n;
      INSERT INTO user_blocks (blocker_id, blocked_id)
      SELECT md5('task4-fixture-' || n)::uuid, {fixture.Actor.Id.Value}
      FROM generate_series(51, 100) n;
      """, Ct);
    await db.Database.ExecuteSqlRawAsync("ANALYZE users; ANALYZE user_genres; ANALYZE user_blocks", Ct);
    commands.Reads.Clear();
    var page = await fixture.Discover(100);
    Assert.Equal(100, page.Items.Length);
    Assert.NotNull(page.NextCursor);
    Assert.All(page.Items, item => Assert.Empty(item.PublicPhotoIds));
    var reads = commands.Reads.ToArray();
    var ranking = Assert.Single(reads, sql => sql.StartsWith("WITH ranked", StringComparison.Ordinal));
    Assert.Equal(1, reads.Count(sql => sql.Contains("JOIN genres", StringComparison.Ordinal)));
    var identityProjection = Assert.Single(reads, sql => sql.Contains("LEFT JOIN user_profiles", StringComparison.Ordinal));
    Assert.DoesNotContain("password_hash", identityProjection);
    Assert.DoesNotContain("email", identityProjection);
    Assert.DoesNotContain("phone_number", identityProjection);
    Assert.Contains("ANY", identityProjection);
    var indices = await db.Database.SqlQueryRaw<string>(
      """SELECT indexdef AS "Value" FROM pg_indexes WHERE tablename IN ('user_genres', 'user_blocks')""")
      .ToListAsync(Ct);
    Assert.Contains(indices, definition => definition.Contains("(genre_id, user_id)", StringComparison.Ordinal));
    Assert.Contains(indices, definition => definition.Contains("(blocked_id, blocker_id)", StringComparison.Ordinal));
    Assert.Contains(indices, definition => definition.Contains("(blocker_id, blocked_id)", StringComparison.Ordinal));
    await using var connection = new NpgsqlConnection(fixture.Database.ConnectionString);
    await connection.OpenAsync(Ct);
    await using var explain = new NpgsqlCommand("EXPLAIN (ANALYZE, BUFFERS) " + ranking, connection);
    explain.Parameters.AddWithValue("actor", NpgsqlDbType.Uuid, fixture.Actor.Id.Value);
    explain.Parameters.AddWithValue("cursor_count", NpgsqlDbType.Integer, DBNull.Value);
    explain.Parameters.AddWithValue("cursor_user", NpgsqlDbType.Uuid, DBNull.Value);
    explain.Parameters.AddWithValue("limit_plus_one", 101);
    await using var reader = await explain.ExecuteReaderAsync(Ct);
    var plan = new List<string>();
    while (await reader.ReadAsync(Ct)) plan.Add(reader.GetString(0));
    Assert.Matches(@"Limit.*actual time=.*rows=101", plan[0]);
    Assert.Contains(plan, line => line.Contains("Buffers:", StringComparison.Ordinal));
    output.WriteLine("Isolated generated fixture: 2,000 additional users; 1,600 additional preferences; 100 blocks; page 100.");
    output.WriteLine(string.Join(Environment.NewLine, plan));
  }

  private static string PublicRoute(Guid target) => $"api/v1/profiles/{target:D}";

  private static async Task AssertValidation(HttpResponseMessage response)
  {
    Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    var envelope = (await response.Content.ReadFromJsonAsync<ApiResponse<object>>(Ct))!;
    Assert.False(envelope.Success);
    Assert.Equal((int)CommonErrorCode.ValidationFailed, envelope.Code);
    Assert.Null(envelope.Data);
    Assert.NotEmpty(envelope.Errors!);
  }

  private sealed class Fixture(
    AuthTestDatabase database, WebApplicationFactory<IdentityController> host, HttpClient client,
    User[] users, Genre[] genres) : IAsyncDisposable
  {
    public AuthTestDatabase Database { get; } = database;
    public WebApplicationFactory<IdentityController> Host { get; } = host;
    public HttpClient Client { get; } = client;
    public User[] Users { get; } = users;
    public Genre[] Genres { get; } = genres;
    public User Actor => Users[0];
    public User Unrelated => Users[7];
    public Guid[] Expected => Users.Skip(1).Take(4).Select(user => user.Id.Value).ToArray();

    public static async Task<Fixture> Create(
      ICurrentUser? caller = null, Commands? commands = null, bool useFixtureCaller = false)
    {
      var database = await AuthTestDatabase.CreateAsync();
      await using var db = database.Open();
      var ids = new[]
      {
        "00000000-0000-0000-0000-000000000001",
        "10000000-0000-0000-0000-000000000001",
        "70000000-ffff-ffff-ffff-ffffffffffff",
        "80000000-0000-0000-0000-000000000001",
        "ffffffff-ffff-ffff-ffff-ffffffffffff",
        "20000000-0000-0000-0000-000000000001",
        "30000000-0000-0000-0000-000000000001",
        "40000000-0000-0000-0000-000000000001"
      }.Select(Guid.Parse).ToArray();
      var users = ids.Select((_, index) => User.RegisterEmail(
        $"discovery-{index}@example.test", database.Hasher.Hash($"secret password {index}"), $"Real member {index}")).ToArray();
      var genres = new[] { Genre.Create("discovery-first", "First real genre", 1),
        Genre.Create("discovery-second", "Second real genre", 2) };
      db.AddRange(users);
      db.AddRange(genres);
      await db.SaveChangesAsync(Ct);
      for (var index = 0; index < users.Length; index++)
        await db.Database.ExecuteSqlInterpolatedAsync(
          $"UPDATE users SET id = {ids[index]} WHERE id = {users[index].Id.Value}", Ct);
      db.ChangeTracker.Clear();
      var loaded = await db.Users.ToListAsync(Ct);
      users = ids.Select(id => loaded.Single(user => user.Id.Value == id)).ToArray();
      for (var index = 0; index < 7; index++)
      {
        db.UserGenres.Add(UserGenre.Create(users[index].Id, genres[0].Id));
        if (index is 0 or 1 or 5 or 6)
          db.UserGenres.Add(UserGenre.Create(users[index].Id, genres[1].Id));
        if (index == 4) continue;
        var profile = UserProfile.Create(users[index].Id);
        profile.Update("Real bio", index == 1 ? new DateOnly(2008, 12, 1) : null,
          0, DateOnly.FromDateTime(database.Clock.GetUtcNow().UtcDateTime));
        db.UserProfiles.Add(profile);
      }
      db.UserBlocks.AddRange(UserBlock.Create(users[0].Id, users[5].Id),
        UserBlock.Create(users[6].Id, users[0].Id));
      var galleryImage = MediaAsset.Create(users[1].Id.Value, "image/png", 100, database.Clock.GetUtcNow(), MediaPurpose.PublicProfile);
      galleryImage.Complete(100, new string('a', 64), database.Clock.GetUtcNow());
      galleryImage.Finish(galleryImage.Claim(database.Clock.GetUtcNow())!.Value, null);
      db.Add(galleryImage);
      await db.SaveChangesAsync(Ct);
      var host = new WebApplicationFactory<IdentityController>().WithWebHostBuilder(builder =>
      {
        builder.UseEnvironment("Production");
        builder.UseSetting("ConnectionStrings:Cozy", database.ConnectionString);
        builder.UseSetting("Jwt:Key", "cozy-discovery-http-test-key-at-least-thirty-two-bytes-long");
        builder.UseSetting("Jwt:Issuer", "cozy-discovery-test");
        builder.UseSetting("Jwt:Audience", "cozy");
        builder.ConfigureServices(services => services.AddSingleton<TimeProvider>(database.Clock));
        builder.ConfigureServices(services =>
        {
          if (caller is not null || useFixtureCaller)
            services.AddScoped<ICurrentUser>(_ => caller ?? new Caller(users[0].Id.Value, true));
          if (commands is not null)
            services.AddDbContext<CozyDbContext>(options => options.AddInterceptors(commands));
        });
      });
      var fixture = new Fixture(database, host, host.CreateClient(), users, genres);
      fixture.Authenticate(fixture.Actor);
      return fixture;
    }

    public void Authenticate(User actor)
    {
      using var scope = Host.Services.CreateScope();
      Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
        scope.ServiceProvider.GetRequiredService<ITokenService>().CreateAccessToken(actor));
    }

    public async Task<DiscoveryPage> Discover(int limit = 30, string? cursor = null)
    {
      var route = $"{DiscoverRoute}?limit={limit}";
      if (cursor is not null) route += $"&cursor={Uri.EscapeDataString(cursor)}";
      using var response = await Client.GetAsync(route, Ct);
      Assert.Equal(HttpStatusCode.OK, response.StatusCode);
      var envelope = (await response.Content.ReadFromJsonAsync<ApiResponse<DiscoveryPage>>(Ct))!;
      Assert.True(envelope.Success);
      return Assert.IsType<DiscoveryPage>(envelope.Data);
    }

    public async ValueTask DisposeAsync()
    {
      Client.Dispose();
      await Host.DisposeAsync();
      await Database.DisposeAsync();
    }
  }

  private sealed record Caller(Guid UserId, bool IsAuthenticated) : ICurrentUser
  {
    public string Role => "User";
  }

  private sealed class Commands(bool gateRanking = false, bool gateHydration = false) : DbCommandInterceptor
  {
    private int _hydrationGated;

    public ConcurrentQueue<string> Reads { get; } = new();
    public TaskCompletionSource RankingEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource ReleaseRanking { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource HydrationEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource ReleaseHydration { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
      DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
      CancellationToken cancellationToken = default)
    {
      Reads.Enqueue(command.CommandText);
      if (gateRanking && command.CommandText.StartsWith("WITH ranked", StringComparison.Ordinal))
      {
        RankingEntered.TrySetResult();
        await ReleaseRanking.Task.WaitAsync(cancellationToken);
      }
      if (gateHydration && command.CommandText.Contains("LEFT JOIN user_profiles", StringComparison.Ordinal)
        && Interlocked.Exchange(ref _hydrationGated, 1) == 0)
      {
        HydrationEntered.TrySetResult();
        await ReleaseHydration.Task.WaitAsync(cancellationToken);
      }
      return result;
    }
  }
}
