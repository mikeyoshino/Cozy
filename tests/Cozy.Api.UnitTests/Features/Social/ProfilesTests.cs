namespace Cozy.Api.UnitTests.Features.Social;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using Cozy.Api.Features.Identity;
using Cozy.Api.Shared.Errors;
using Cozy.Api.UnitTests.Features.Identity;
using Cozy.Application;
using Cozy.Application.Abstractions;
using Cozy.Application.Common.Behaviors;
using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Identity;
using Cozy.Contracts.Features.Identity.Authentication;
using Cozy.Contracts.Features.Profiles;
using Cozy.Domain.Common;
using Cozy.Domain.Features.Genres;
using Cozy.Domain.Features.Identity;
using Cozy.Infrastructure;
using Cozy.Infrastructure.Persistence;
using MediatR;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public sealed class ProfilesTests
{
  private static CancellationToken Ct => TestContext.Current.CancellationToken;
  private const string Route = "api/v1/me/profile";

  [Theory]
  [InlineData("2006-12-01", "2026-11-30", 19)]
  [InlineData("2006-12-01", "2026-12-01", 20)]
  [InlineData("2004-02-29", "2025-02-27", 20)]
  [InlineData("2004-02-29", "2025-02-28", 21)]
  public void Age_is_calculated_at_the_event_day_including_leap_day_anniversaries(
    string birth, string eventDay, int expected)
  {
    Assert.Equal(expected, Age("AgeAt", DateOnly.Parse(birth), DateOnly.Parse(eventDay)));
  }

  [Fact]
  public void Age_policy_accepts_a_nullable_maximum_age()
  {
    var policy = typeof(User).Assembly.GetType("Cozy.Domain.Features.Parties.PartyAgePolicy");
    Assert.NotNull(policy);
    Assert.Equal(typeof(int?), policy.GetMethod("Eligible")!.GetParameters()[3].ParameterType);
  }

  [Theory]
  [InlineData("2026-11-30", 20, null, false)]
  [InlineData("2026-12-01", 20, null, true)]
  [InlineData("2036-12-01", 20, null, true)]
  [InlineData("2086-12-01", 20, null, true)]
  [InlineData("2026-11-30", 20, 20, false)]
  [InlineData("2026-12-01", 20, 20, true)]
  [InlineData("2027-12-01", 20, 20, false)]
  [InlineData("2026-12-01", 21, 30, false)]
  [InlineData("2027-12-01", 21, 30, true)]
  [InlineData("2036-11-30", 20, 30, true)]
  [InlineData("2036-12-01", 20, 30, true)]
  [InlineData("2037-12-01", 20, 30, false)]
  public void Age_policy_uses_inclusive_bounds_and_null_means_no_upper_bound(
    string eventDay, int minimumAge, int? maximumAge, bool expected)
  {
    var birthday = new DateOnly(2006, 12, 1);
    Assert.Equal(expected, (bool)Age("Eligible", birthday, DateOnly.Parse(eventDay), minimumAge, maximumAge));
  }

  [Theory]
  [InlineData("AgeAt")]
  [InlineData("Eligible")]
  public void Age_policy_rejects_birth_dates_after_the_event_with_a_domain_validation_code(string method)
  {
    var eventDay = new DateOnly(2026, 12, 1);
    object?[] arguments = method == "AgeAt"
      ? [eventDay.AddDays(1), eventDay]
      : [eventDay.AddDays(1), eventDay, 20, null];
    var exception = Assert.IsType<DomainException>(
      Assert.Throws<TargetInvocationException>(() => Age(method, arguments)).InnerException);
    Assert.Equal("party_birth_date_invalid", exception.Code);
  }

  [Theory]
  [InlineData(19, null)]
  [InlineData(19, 30)]
  [InlineData(20, 19)]
  public void Age_policy_rejects_invalid_ranges_with_a_domain_validation_code(int minimumAge, int? maximumAge)
  {
    var exception = Assert.IsType<DomainException>(
      Assert.Throws<TargetInvocationException>(() =>
        Age("Eligible", new DateOnly(2006, 12, 1), new DateOnly(2026, 12, 1), minimumAge, maximumAge)).InnerException);
    Assert.Equal("party_age_range_invalid", exception.Code);
  }

  [Theory]
  [InlineData("party_birth_date_invalid")]
  [InlineData("party_age_range_invalid")]
  public void Party_policy_failures_map_to_finite_common_validation_errors(string code)
  {
    var error = DomainErrors.ToApiError(new DomainException(code, "The party policy input is invalid."));
    Assert.Equal((int)CommonErrorCode.ValidationFailed, error.Code);
    Assert.Equal((int)HttpStatusCode.BadRequest, error.Status);
  }

  [Fact]
  public void Public_profile_json_has_no_birth_date_or_identity_credentials()
  {
    var publicProfile = new PublicProfileDto(Guid.NewGuid(), "Member", "Hello", null, null, [], []);
    using var json = JsonDocument.Parse(JsonSerializer.Serialize(publicProfile, JsonSerializerOptions.Web));
    foreach (var field in new[] { "birthDate", "email", "phoneNumber", "passwordHash" })
      Assert.False(json.RootElement.TryGetProperty(field, out _));
    Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("selfDeclaredAge").ValueKind);
  }

  [Fact]
  public async Task Legacy_account_has_real_name_empty_preferences_and_missing_birth_date_without_writes()
  {
    await using var test = await AuthTestDatabase.CreateAsync();
    var seed = await Seed(test);
    using var provider = Provider(test, seed.User.Id.Value);
    var own = Success(await Get(provider));
    Assert.Equal(seed.User.Id.Value, own.UserId);
    Assert.Equal("Existing member", own.DisplayName);
    Assert.Equal("", own.Bio);
    Assert.Empty(own.GenreIds);
    Assert.Empty(own.PublicPhotoIds);
    Assert.Null(own.AvatarMediaId);
    Assert.Null(own.BirthDate);
    Assert.Equal(0, own.Version);
    Assert.True(own.NeedsPreferences);
    Assert.True(own.NeedsBirthDate);
    await AssertUnchanged(test, seed, profileExists: false);
  }

  [Fact]
  public async Task Update_persists_date_only_preferences_and_unicode_text_without_signup_age_restriction()
  {
    await using var test = await AuthTestDatabase.CreateAsync();
    var seed = await Seed(test);
    using var provider = Provider(test, seed.User.Id.Value);
    using var scope = provider.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<CozyDbContext>();
    await db.Database.OpenConnectionAsync(Ct);
    await db.Database.ExecuteSqlRawAsync("SET TIME ZONE 'Pacific/Kiritimati'", Ct);
    Assert.Equal("Pacific/Kiritimati",
      await db.Database.SqlQueryRaw<string>("SELECT current_setting('TimeZone') AS \"Value\"").SingleAsync(Ct));
    var birthDate = new DateOnly(2008, 12, 1);
    var displayName = string.Concat(Enumerable.Repeat("🎵", 80));
    var bio = string.Concat(Enumerable.Repeat("🎵", 500));
    var updated = Success(await Send(scope.ServiceProvider, Update(displayName, $"  {bio}  ", birthDate, [seed.First.Id.Value], 0)));
    Assert.Equal(displayName, updated.DisplayName);
    Assert.Equal(bio, updated.Bio);
    Assert.Equal(birthDate, updated.BirthDate);
    Assert.Equal([seed.First.Id.Value], updated.GenreIds);
    Assert.Equal(1, updated.Version);
    Assert.False(updated.NeedsPreferences);
    Assert.False(updated.NeedsBirthDate);
    var reread = Success(await Get(provider));
    Assert.Equal(updated.BirthDate, reread.BirthDate);
    Assert.Equal(updated.Bio, reread.Bio);
    Assert.Equal(updated.GenreIds, reread.GenreIds);
    using var json = JsonDocument.Parse(JsonSerializer.Serialize(reread, JsonSerializerOptions.Web));
    Assert.Equal("2008-12-01", json.RootElement.GetProperty("birthDate").GetString());
    await using var observer = test.Open();
    var user = await observer.Users.SingleAsync(Ct);
    Assert.Equal(displayName, user.DisplayName);
    Assert.Equal(seed.User.Email, user.Email);
    Assert.Equal(seed.User.PasswordHash, user.PasswordHash);
    var profile = observer.Model.GetEntityTypes().Single(x => x.ClrType.Name == "UserProfile");
    Assert.Equal("date", profile.FindProperty("BirthDate")!.GetColumnType());
  }

  [Fact]
  public async Task Null_birth_date_remains_missing_after_preferences_are_saved()
  {
    await using var test = await AuthTestDatabase.CreateAsync();
    var seed = await Seed(test);
    using var provider = Provider(test, seed.User.Id.Value);
    var own = Success(await Put(provider, Update("Renamed", "  Bio  ", null, [seed.First.Id.Value], 0)));
    Assert.Null(own.BirthDate);
    Assert.True(own.NeedsBirthDate);
    Assert.False(own.NeedsPreferences);
    Assert.Equal("Bio", Success(await Get(provider)).Bio);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task Invalid_genre_rejects_the_whole_write_without_creating_or_changing_profile(bool existing)
  {
    await using var test = await AuthTestDatabase.CreateAsync();
    var seed = await Seed(test);
    using var provider = Provider(test, seed.User.Id.Value);
    if (existing) Success(await Put(provider, Original(seed)));
    var invalid = await Put(provider, Update("Wrong name", "Wrong bio", new(2000, 1, 1),
      [seed.Second.Id.Value, Guid.NewGuid()], existing ? 1 : 0));
    Assert.Equal(ApiError.From(ProfilesErrorCode.InvalidGenre), invalid.Error);
    await AssertUnchanged(test, seed, existing);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task Stale_expected_version_rolls_back_name_bio_birth_date_and_preferences(bool existing)
  {
    await using var test = await AuthTestDatabase.CreateAsync();
    var seed = await Seed(test);
    using var provider = Provider(test, seed.User.Id.Value);
    if (existing) Success(await Put(provider, Original(seed)));
    var stale = await Put(provider, Update("Wrong name", "Wrong bio", new(2000, 1, 1),
      [seed.Second.Id.Value], existing ? 0 : 1));
    Assert.Equal(ApiError.From(ProfilesErrorCode.ProfileVersionConflict), stale.Error);
    await AssertUnchanged(test, seed, existing);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task Concurrent_updates_in_separate_contexts_have_one_winner_and_one_version_conflict(bool existing)
  {
    await using var test = await AuthTestDatabase.CreateAsync();
    var seed = await Seed(test);
    using var provider = Provider(test, seed.User.Id.Value);
    if (existing) Success(await Put(provider, Original(seed)));
    var expectedVersion = existing ? 1 : 0;
    var results = await Task.WhenAll(
      Put(provider, Update("First", "First bio", new(2008, 1, 1), [seed.First.Id.Value], expectedVersion)),
      Put(provider, Update("Second", "Second bio", new(2007, 1, 1), [seed.Second.Id.Value], expectedVersion)));
    var winner = Success(Assert.Single(results, result => result.IsSuccess));
    Assert.Equal(ApiError.From(ProfilesErrorCode.ProfileVersionConflict),
      Assert.Single(results, result => !result.IsSuccess).Error);
    var persisted = Success(await Get(provider));
    Assert.Equal(winner.DisplayName, persisted.DisplayName);
    Assert.Equal(winner.Bio, persisted.Bio);
    Assert.Equal(winner.BirthDate, persisted.BirthDate);
    Assert.Equal(winner.GenreIds, persisted.GenreIds);
    Assert.Equal(expectedVersion + 1, persisted.Version);
  }

  [Fact]
  public async Task Pretracked_user_is_reloaded_inside_the_lock_and_overlapping_genres_are_replaced_safely()
  {
    await using var test = await AuthTestDatabase.CreateAsync();
    var seed = await Seed(test);
    using var provider = Provider(test, seed.User.Id.Value);
    Success(await Put(provider, Original(seed)));
    using var scope = provider.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<CozyDbContext>();
    await db.Users.SingleAsync(Ct);
    Success(await Send(scope.ServiceProvider, Query()));
    Success(await Put(provider, Update("Other writer", "Other bio", null, [seed.Second.Id.Value], 1)));
    var result = Success(await Send(scope.ServiceProvider,
      Update("Latest", "Latest bio", null, [seed.First.Id.Value, seed.Second.Id.Value], 2)));
    Assert.Equal(3, result.Version);
    var unchanged = Success(await Send(scope.ServiceProvider,
      Update("Latest", "Latest bio", null, [seed.First.Id.Value, seed.Second.Id.Value], 3)));
    Assert.Equal(4, unchanged.Version);
    Assert.Equal(2, unchanged.GenreIds.Length);
    Assert.Equal("Latest", Success(await Get(provider)).DisplayName);
  }

  [Fact]
  public async Task Own_profile_cannot_return_another_users_private_birth_date()
  {
    await using var test = await AuthTestDatabase.CreateAsync();
    var seed = await Seed(test);
    using var owner = Provider(test, seed.User.Id.Value);
    var privateDate = new DateOnly(2001, 3, 4);
    Success(await Put(owner, Update("Private owner", "Private bio", privateDate, [seed.First.Id.Value], 0)));
    await using var db = test.Open();
    var other = User.Register("+66899999999", "Other member");
    db.Users.Add(other);
    await db.SaveChangesAsync(Ct);
    using var caller = Provider(test, other.Id.Value);
    var own = Success(await Get(caller));
    Assert.Equal(other.Id.Value, own.UserId);
    Assert.Null(own.BirthDate);
    Assert.Empty(own.GenreIds);
    Assert.Equal("Other member", own.DisplayName);
    Assert.DoesNotContain("2001-03-04", JsonSerializer.Serialize(own, JsonSerializerOptions.Web));
    Assert.Null(RequireContract("UpdateOwnProfile.UpdateOwnProfileCommand").GetProperty("UserId"));
    Assert.Empty(RequireContract("GetOwnProfile.GetOwnProfileQuery").GetConstructors().Single().GetParameters());
  }

  [Fact]
  public async Task Missing_and_unauthenticated_callers_use_existing_identity_errors_for_reads_and_writes()
  {
    await using var test = await AuthTestDatabase.CreateAsync();
    var seed = await Seed(test);
    foreach (var actor in new[] { Guid.Empty, Guid.NewGuid() })
    {
      using var provider = Provider(test, actor, actor != Guid.Empty);
      var expected = actor == Guid.Empty
        ? ApiError.From(CommonErrorCode.Unauthorized)
        : ApiError.From(IdentityErrorCode.UserNotFound);
      Assert.Equal(expected, (await Get(provider)).Error);
      Assert.Equal(expected, (await Put(provider, Original(seed))).Error);
    }
    await AssertUnchanged(test, seed, profileExists: false);
  }

  [Theory]
  [InlineData("name")]
  [InlineData("emptyName")]
  [InlineData("nullBio")]
  [InlineData("bio")]
  [InlineData("futureBirthDate")]
  [InlineData("genres")]
  [InlineData("duplicateGenres")]
  [InlineData("emptyGenreId")]
  [InlineData("version")]
  public async Task Contract_validation_rejects_invalid_input_before_any_write(string invalidField)
  {
    await using var test = await AuthTestDatabase.CreateAsync();
    var seed = await Seed(test);
    using var provider = Provider(test, seed.User.Id.Value);
    var name = invalidField == "name" ? string.Concat(Enumerable.Repeat("🎵", 81))
      : invalidField == "emptyName" ? "  " : "Member";
    var bio = invalidField == "nullBio" ? null : invalidField == "bio"
      ? string.Concat(Enumerable.Repeat("🎵", 501)) : "Bio";
    DateOnly? birth = invalidField == "futureBirthDate" ? new(2026, 11, 27) : null;
    var genres = invalidField switch
    {
      "genres" => Array.Empty<Guid>(),
      "duplicateGenres" => new[] { seed.First.Id.Value, seed.First.Id.Value },
      "emptyGenreId" => new[] { Guid.Empty },
      _ => new[] { seed.First.Id.Value }
    };
    var exception = await Assert.ThrowsAsync<CozyValidationException>(
      () => Put(provider, Update(name, bio, birth, genres, invalidField == "version" ? -1 : 0)));
    Assert.NotEmpty(exception.Errors);
    await AssertUnchanged(test, seed, profileExists: false);
  }

  [Fact]
  public async Task Foundation_tables_enforce_typed_foreign_keys_directional_blocks_and_nine_photo_slots()
  {
    await using var test = await AuthTestDatabase.CreateAsync();
    var seed = await Seed(test);
    await using var db = test.Open();
    foreach (var entityName in new[] { "UserProfile", "UserGenre", "PublicProfilePhoto", "UserBlock" })
    {
      var entity = db.Model.GetEntityTypes().SingleOrDefault(x => x.ClrType.Name == entityName);
      Assert.NotNull(entity);
      foreach (var foreignKey in entity.GetForeignKeys())
        Assert.Equal(foreignKey.PrincipalKey.Properties.Select(x => x.ClrType),
          foreignKey.Properties.Select(x => Nullable.GetUnderlyingType(x.ClrType) ?? x.ClrType));
    }
    var other = User.Register("+66899999998", "Other");
    db.Users.Add(other);
    await db.SaveChangesAsync(Ct);
    await db.Database.ExecuteSqlInterpolatedAsync(
      $"INSERT INTO user_blocks (blocker_id, blocked_id) VALUES ({seed.User.Id.Value}, {other.Id.Value}), ({other.Id.Value}, {seed.User.Id.Value})", Ct);
    await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
      $"INSERT INTO user_blocks (blocker_id, blocked_id) VALUES ({seed.User.Id.Value}, {seed.User.Id.Value})", Ct));
    await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
      $"INSERT INTO user_genres (user_id, genre_id) VALUES ({seed.User.Id.Value}, {Guid.NewGuid()})", Ct));
    var media = Cozy.Domain.Features.Media.MediaAsset.Create(seed.User.Id.Value, "image/png", 100,
      test.Clock.GetUtcNow());
    db.Set<Cozy.Domain.Features.Media.MediaAsset>().Add(media);
    await db.SaveChangesAsync(Ct);
    await db.Database.ExecuteSqlInterpolatedAsync(
      $"INSERT INTO public_profile_photos (user_id, media_id, position) VALUES ({seed.User.Id.Value}, {media.Id}, 0)", Ct);
    await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
      $"INSERT INTO public_profile_photos (user_id, media_id, position) VALUES ({seed.User.Id.Value}, {Guid.NewGuid()}, 1)", Ct));
    await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
      $"UPDATE public_profile_photos SET position = 9 WHERE user_id = {seed.User.Id.Value}", Ct));
    await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
      $"UPDATE public_profile_photos SET position = -1 WHERE user_id = {seed.User.Id.Value}", Ct));
  }

  [Fact]
  public async Task Profile_http_routes_use_authorization_private_json_and_existing_error_envelopes()
  {
    await using var test = await AuthTestDatabase.CreateAsync();
    var seed = await Seed(test);
    using var host = new WebApplicationFactory<IdentityController>().WithWebHostBuilder(builder =>
    {
      builder.UseEnvironment("Production");
      builder.UseSetting("ConnectionStrings:Cozy", test.ConnectionString);
      builder.UseSetting("Jwt:Key", "cozy-profiles-http-test-key-at-least-thirty-two-bytes-long");
      builder.UseSetting("Jwt:Issuer", "cozy-profiles-test");
      builder.UseSetting("Jwt:Audience", "cozy");
    });
    using var client = host.CreateClient();
    using var anonymous = await client.GetAsync(Route, Ct);
    Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
    using var login = await client.PostAsJsonAsync(RegisterEmailCommand.RouteTemplate,
      new RegisterEmailCommand("profile-http@example.com", "long password??"), Ct);
    var session = (await login.Content.ReadFromJsonAsync<ApiResponse<AuthSessionResponse>>(Ct))!.Data!;
    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
    using var update = await client.PutAsJsonAsync(Route, new
    {
      displayName = "HTTP member", bio = "  Private bio  ", birthDate = "2008-12-01",
      genreIds = new[] { seed.First.Id.Value }, expectedVersion = 0, userId = seed.User.Id.Value
    }, Ct);
    Assert.Equal(HttpStatusCode.OK, update.StatusCode);
    var updated = (await update.Content.ReadFromJsonAsync<ApiResponse<OwnProfileDto>>(Ct))!;
    Assert.True(updated.Success);
    Assert.Equal(new DateOnly(2008, 12, 1), updated.Data!.BirthDate);
    Assert.Equal(session.User.Id, updated.Data.UserId);
    using var stale = await client.PutAsJsonAsync(Route, new
    {
      displayName = "Wrong", bio = "Wrong", birthDate = "2000-01-01",
      genreIds = new[] { seed.Second.Id.Value }, expectedVersion = 0
    }, Ct);
    Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
    var rejected = (await stale.Content.ReadFromJsonAsync<ApiResponse<OwnProfileDto>>(Ct))!;
    Assert.False(rejected.Success);
    Assert.Equal((int)ProfilesErrorCode.ProfileVersionConflict, rejected.Code);
    Assert.Null(rejected.Data);
    Assert.DoesNotContain("2000-01-01", await stale.Content.ReadAsStringAsync(Ct));
    using var read = await client.GetAsync($"{Route}?userId={seed.User.Id.Value}", Ct);
    var own = (await read.Content.ReadFromJsonAsync<ApiResponse<OwnProfileDto>>(Ct))!.Data!;
    Assert.Equal("Private bio", own.Bio);
    Assert.Equal(session.User.Id, own.UserId);
    using var forbiddenPath = await client.GetAsync($"{Route}/{seed.User.Id.Value}", Ct);
    Assert.Equal(HttpStatusCode.NotFound, forbiddenPath.StatusCode);
    await using var observer = test.Open();
    var untargeted = await observer.Users.SingleAsync(user => user.Id == seed.User.Id, Ct);
    Assert.Equal("Existing member", untargeted.DisplayName);
  }

  private static object Age(string method, params object?[] arguments)
  {
    var policy = typeof(User).Assembly.GetType("Cozy.Domain.Features.Parties.PartyAgePolicy");
    Assert.NotNull(policy);
    return policy.GetMethod(method, BindingFlags.Public | BindingFlags.Static)!.Invoke(null, arguments)!;
  }

  private static Type RequireContract(string suffix)
  {
    var type = typeof(OwnProfileDto).Assembly.GetType($"Cozy.Contracts.Features.Profiles.{suffix}");
    Assert.NotNull(type);
    return type;
  }

  private static object Query() => Activator.CreateInstance(RequireContract("GetOwnProfile.GetOwnProfileQuery"))!;
  private static object Update(string name, string? bio, DateOnly? birth, Guid[] genres, long version) =>
    Activator.CreateInstance(RequireContract("UpdateOwnProfile.UpdateOwnProfileCommand"), name, bio, birth, genres, version)!;

  private static object Original(Seeded seed) =>
    Update("Existing member", "Original bio", new(2006, 12, 1), [seed.First.Id.Value], 0);

  private static ServiceProvider Provider(AuthTestDatabase test, Guid actor, bool authenticated = true)
  {
    var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      ["ConnectionStrings:Cozy"] = test.ConnectionString
    }).Build();
    var services = new ServiceCollection();
    services.AddLogging();
    services.AddApplication(type => type.Namespace?.StartsWith("Cozy.Application.Features.Profiles.", StringComparison.Ordinal) == true);
    services.AddInfrastructure(configuration);
    services.AddSingleton<TimeProvider>(test.Clock);
    services.AddScoped<ICurrentUser>(_ => new Caller(actor, authenticated));
    return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
  }

  private static async Task<Result<OwnProfileDto>> Send(IServiceProvider services, object request) =>
    Assert.IsType<Result<OwnProfileDto>>(await services.GetRequiredService<ISender>().Send(request, Ct));

  private static async Task<Result<OwnProfileDto>> Get(ServiceProvider provider)
  {
    using var scope = provider.CreateScope();
    return await Send(scope.ServiceProvider, Query());
  }

  private static async Task<Result<OwnProfileDto>> Put(ServiceProvider provider, object request)
  {
    using var scope = provider.CreateScope();
    return await Send(scope.ServiceProvider, request);
  }

  private static OwnProfileDto Success(Result<OwnProfileDto> result)
  {
    Assert.True(result.IsSuccess, result.Error?.Message);
    return Assert.IsType<OwnProfileDto>(result.Value);
  }

  private static async Task<Seeded> Seed(AuthTestDatabase test)
  {
    await using var db = test.Open();
    var user = User.RegisterEmail("existing@example.com", test.Hasher.Hash("existing password"), "Existing member");
    var first = Genre.Create("profile-first", "First genre", 1);
    var second = Genre.Create("profile-second", "Second genre", 2);
    db.AddRange(user, first, second);
    await db.SaveChangesAsync(Ct);
    return new(user, first, second);
  }

  private static async Task AssertUnchanged(AuthTestDatabase test, Seeded seed, bool profileExists)
  {
    await using var db = test.Open();
    var user = await db.Users.SingleAsync(Ct);
    Assert.Equal("Existing member", user.DisplayName);
    Assert.Equal(seed.User.Email, user.Email);
    Assert.Equal(seed.User.PasswordHash, user.PasswordHash);
    using var provider = Provider(test, seed.User.Id.Value);
    var own = Success(await Get(provider));
    Assert.Equal(profileExists ? "Original bio" : "", own.Bio);
    Assert.Equal(profileExists ? new DateOnly(2006, 12, 1) : (DateOnly?)null, own.BirthDate);
    Assert.Equal(profileExists ? 1 : 0, own.Version);
    Assert.Equal(profileExists ? [seed.First.Id.Value] : Array.Empty<Guid>(), own.GenreIds);
    var count = await db.Database.SqlQueryRaw<int>("SELECT count(*)::integer AS \"Value\" FROM user_profiles").SingleAsync(Ct);
    Assert.Equal(profileExists ? 1 : 0, count);
  }

  private sealed record Seeded(User User, Genre First, Genre Second);
  private sealed record Caller(Guid UserId, bool IsAuthenticated) : ICurrentUser
  {
    public string Role => "User";
  }
}
