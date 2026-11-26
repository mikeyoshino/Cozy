namespace Cozy.Api.UnitTests.Features.Gigs;

using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Cozy.Contracts.Common;
using Cozy.Contracts.Club;
using Cozy.Contracts.Features.Bookings;
using Cozy.Contracts.Features.Venues.GetVenue;
using Cozy.Contracts.Features.Gigs;
using Cozy.Contracts.Features.Gigs.GetVenueSchedule;
using Cozy.Contracts.Features.Radar.SearchRadar;
using Cozy.Domain.Features.Artists;
using Cozy.Domain.Features.Genres;
using Cozy.Domain.Features.Gigs;
using Cozy.Domain.Features.Venues;
using Cozy.Domain.Features.Ticketing;
using Cozy.Domain.Features.Promotions;
using Cozy.Infrastructure.Features.VenueMemberships;
using Cozy.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using Xunit;

public sealed class CalendarPostgresTests
{
  public static bool HasPostgres => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("COZY_TEST_POSTGRES"));
  private sealed class TestClock : TimeProvider
  {
    public DateTimeOffset Now { get; set; } = new(2026, 11, 23, 16, 45, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => Now;
  }

  [Fact(SkipUnless = nameof(HasPostgres), Skip = "Set COZY_TEST_POSTGRES to an instance where the test can create its disposable database.")]
  public async Task Calendar_saves_and_copies_are_public_and_preserve_booking_and_permission_checks()
  {
    var ct = TestContext.Current.CancellationToken;
    var clock = new TestClock();
    var cs = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("COZY_TEST_POSTGRES"))
    { Database = $"cozy_schedule_test_{Guid.NewGuid():N}" }.ConnectionString;
    await using var db = new CozyDbContext(new DbContextOptionsBuilder<CozyDbContext>().UseNpgsql(cs).Options);
    var media = Directory.CreateTempSubdirectory("cozy-artist-test-");
    try
    {
      await db.Database.MigrateAsync("20261124065120_AddCalendarColors", ct);
      var owner = Guid.NewGuid();
      var staff = Guid.NewGuid();
      var publisherId = Guid.NewGuid();
      var genre = Genre.Create($"night-{Guid.NewGuid():N}", "Indie", 1);
      var artist = Artist.Create("Midnight Trio", true, [genre.Id.Value]);
      var venue = Venue.Create("Midnight Club", "Test", 13, 100, owner, [genre.Id.Value]);
      var other = Venue.Create("Second room", "Test", 13, 100, owner, [genre.Id.Value]);
      var day = new DateOnly(2026, 11, 23);
      var archived = Gig.Schedule(venue.Id.Value, day, new(23, 30), new(1, 0), "Private rehearsal", [artist.Id.Value]);
      var linkedTicket = TicketType.Create(archived.Id.Value, "Standing", 100, 5);
      db.AddRange(venue, other, genre, artist, archived);
      await db.SaveChangesAsync(ct);
      // Insert the pre-upgrade ticket using the columns available at the pinned migration.
      await db.Database.ExecuteSqlInterpolatedAsync($"""
        INSERT INTO ticket_types (id, gig_id, name, price, capacity, sold)
        VALUES ({linkedTicket.Id.Value}, {archived.Id.Value}, {linkedTicket.Name}, {linkedTicket.Price}, {linkedTicket.Capacity}, 0)
        """, ct);
      var savedPlan = Guid.NewGuid();
      const string oldLayout = """[{"Cell":0,"Label":"F1"},{"Cell":1,"Label":"Stage","Kind":"stage","X":50,"Y":50}]""";
      await db.Database.ExecuteSqlInterpolatedAsync($"""
        INSERT INTO venue_floor_plans (venue_id, id, name, tables_json, version)
        VALUES ({venue.Id.Value}, {savedPlan}, 'Old floor', {oldLayout}::jsonb, 3)
        """, ct);
      // In the previous calendar schema, status zero represented an unpublished performance.
      await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE gigs SET status = 0 WHERE id = {archived.Id.Value}", ct);
      await db.Database.MigrateAsync(ct);
      var upgradedPlan = (await db.Set<Cozy.Infrastructure.Features.Venues.VenueFloorPlan>().AsNoTracking()
        .SingleAsync(x => x.Id == savedPlan, ct)).Details();
      Assert.NotNull(upgradedPlan.PlanRevisionId);
      Assert.All(upgradedPlan.Tables, t => Assert.NotNull(t.ObjectId));
      Assert.NotNull(upgradedPlan.Tables[0].TableId);
      Assert.Null(upgradedPlan.Tables[1].TableId);
      Assert.Equal(3, upgradedPlan.Version);
      await db.Entry(archived).ReloadAsync(ct);
      Assert.Equal(GigStatus.Archived, archived.Status);
      Assert.Equal(archived.Id.Value, (await db.TicketTypes.AsNoTracking().SingleAsync(ct)).GigId);
      var scheduler = await db.Set<ClubRoleRecord>().SingleAsync(r => r.VenueId == venue.Id.Value && r.Name == "Scheduler", ct);
      var publisherRole = new ClubRoleRecord { VenueId = venue.Id.Value, Name = "Calendar desk", Permission = "101" };
      db.Add(publisherRole);
      db.Add(new ClubMembership { UserId = publisherId, VenueId = venue.Id.Value, RoleId = publisherRole.Id, IsActive = true });
      db.Add(new ClubMembership { UserId = staff, VenueId = venue.Id.Value, RoleId = scheduler.Id, IsActive = true });
      await db.SaveChangesAsync(ct);
      var signingKey = new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32));
      using var club = new WebApplicationFactory<Cozy.Club.Api.Features.Gigs.PerformancesController>()
        .WithWebHostBuilder(b =>
        {
          b.UseSetting("ConnectionStrings:Cozy", cs);
          b.UseSetting("ArtistMedia:Root", media.FullName);
          b.ConfigureTestServices(s =>
          {
            s.AddSingleton<TimeProvider>(clock);
            s.AddDataProtection().UseEphemeralDataProtectionProvider();
            s.PostConfigure<JwtBearerOptions>("Bearer", o =>
            {
              o.TokenValidationParameters.ValidIssuer = "calendar-test";
              o.TokenValidationParameters.ValidAudience = "cozy.club";
              o.TokenValidationParameters.IssuerSigningKey = signingKey;
            });
          });
        });
      using var customer = new WebApplicationFactory<Cozy.Api.Features.Radar.RadarController>()
        .WithWebHostBuilder(b =>
        {
          b.UseEnvironment("Testing");
          b.UseSetting("ConnectionStrings:Cozy", cs);
          b.UseSetting("ArtistMedia:Root", media.FullName);
          b.ConfigureTestServices(s =>
          {
            s.AddSingleton<TimeProvider>(clock);
            s.PostConfigure<JwtBearerOptions>("Bearer", o =>
            {
              o.TokenValidationParameters.ValidIssuer = "calendar-test";
              o.TokenValidationParameters.ValidAudience = "cozy.customer";
              o.TokenValidationParameters.IssuerSigningKey = signingKey;
            });
          });
        });
      using var manager = club.CreateClient();
      using var editor = club.CreateClient();
      using var publisher = club.CreateClient();
      using var publicApi = customer.CreateClient();
      using var publicClub = club.CreateClient();
      Authenticate(manager, owner, signingKey);
      Authenticate(editor, staff, signingKey);
      Authenticate(publisher, publisherId, signingKey);
      string root = $"api/v1/club/venues/{venue.Id.Value}";
      string otherRoot = $"api/v1/club/venues/{other.Id.Value}";
      async Task<GenreOption> AddGenreAt(HttpClient client, string venueRoot, string name)
      {
        using var response = await client.PostAsJsonAsync($"{venueRoot}/artists/genres", new AddGenre(name), ct);
        response.EnsureSuccessStatusCode();
        var envelope = await response.Content.ReadFromJsonAsync<ApiResponse<GenreOption>>(ct);
        Assert.True(envelope?.Success);
        return envelope!.Data!;
      }

      Assert.Equal(genre.Id.Value, (await AddGenreAt(editor, root, "  INDIE ")).Id);
      using var forbiddenGenre = await editor.PostAsJsonAsync($"{otherRoot}/artists/genres", new AddGenre("Indie"), ct);
      Assert.Equal(HttpStatusCode.Forbidden, forbiddenGenre.StatusCode);
      using var emptyGenre = await editor.PostAsJsonAsync($"{root}/artists/genres", new AddGenre(" "), ct);
      Assert.Equal(HttpStatusCode.BadRequest, emptyGenre.StatusCode);
      const string thaiGenre = "ลูกทุ่ง";
      var concurrentGenres = await Task.WhenAll(AddGenreAt(editor, root, thaiGenre), AddGenreAt(manager, otherRoot, $" {thaiGenre} "));
      Assert.Equal(concurrentGenres[0], concurrentGenres[1]);
      Assert.Equal(thaiGenre, concurrentGenres[0].Name);
      Assert.Equal(concurrentGenres[0], Assert.Single(await Read<GenreOption[]>(editor, $"{root}/artists/genres", ct), g => g.Name == thaiGenre));

      string storefront = $"api/v1/venues/{venue.Id.Value}/schedule";
      const string radar = "api/v1/radar?latitude=13&longitude=100&radiusKm=5";
      var performance = new PerformanceDetails(day, new TimeOnly(23, 30), new TimeOnly(1, 0), venue.Id.Value, [artist.Id.Value],
        InternalNote: "Private load-in", RepeatThrough: day.AddDays(7), Color: "#bB32C1");
      using var invalidImage = await Post(editor, $"{root}/artists",
        new ArtistDetails("Local Quartet", true, "ftp://example.com/photo.png", [genre.Id.Value]), Guid.NewGuid(), ct);
      Assert.Equal(HttpStatusCode.BadRequest, invalidImage.StatusCode);
      var invalidEnvelope = await invalidImage.Content.ReadFromJsonAsync<ApiResponse<MutationResult>>(ct);
      Assert.Equal("The image URL must use HTTP or HTTPS.", invalidEnvelope?.Message);

      var details = new ArtistDetails("Local Quartet", true, null, [genre.Id.Value], Color: "#0055aA");
      using var invalidArtistColor = await Post(editor, $"{root}/artists", details with { Color = "#abc" }, Guid.NewGuid(), ct);
      Assert.Equal(HttpStatusCode.BadRequest, invalidArtistColor.StatusCode);
      using var invalidPerformanceColor = await Post(manager, $"{root}/performances", performance with { Color = "blue" }, Guid.NewGuid(), ct);
      Assert.Equal(HttpStatusCode.BadRequest, invalidPerformanceColor.StatusCode);
      await VerifyArtistUpload(editor, publicClub, publicApi, root, otherRoot, details with { Name = "Artist with photo" }, media.FullName, ct);
      await VerifyBookingBanner(manager, publisher, publicApi, venue.Id.Value, ct);
      var localArtist = Assert.Single(await Send(editor, $"{root}/artists", details, Guid.NewGuid(), ct));
      var created = Assert.Single(await Read<CatalogArtist[]>(editor, $"{root}/artists", ct), a => a.Id == localArtist);
      Assert.Equal(details.Color, created.Color);
      Assert.Equal(details.Name, created.Name);
      using var duplicateArtist = await Post(editor, $"{root}/artists", details with { Name = "  LOCAL QUARTET  " }, Guid.NewGuid(), ct);
      Assert.Equal(HttpStatusCode.Conflict, duplicateArtist.StatusCode);
      var nameRace = await Task.WhenAll(Post(editor, $"{root}/artists", details with { Name = "Acoustic" }, Guid.NewGuid(), ct),
        Post(manager, $"{root}/artists", details with { Name = " ACOUSTIC " }, Guid.NewGuid(), ct));
      Assert.Single(nameRace, response => response.StatusCode == HttpStatusCode.OK);
      Assert.Single(nameRace, response => response.StatusCode == HttpStatusCode.Conflict);
      Assert.True(created.IsBand);
      Assert.Equal(genre.Id.Value, Assert.Single(created.GenreIds));
      Assert.Equal(venue.Id.Value, created.SourceVenueId);
      Assert.False(created.IsReviewed);
      Assert.Equal(1, created.Version);

      var edited = details with { Name = "Local Solo", IsBand = false, ImageUrl = "https://example.com/solo.png", Version = created.Version, Color = "#12CCee" };
      using var editArtist = new HttpRequestMessage(HttpMethod.Put, $"{root}/artists/{localArtist}") { Content = JsonContent.Create(edited) };
      editArtist.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
      using var editResponse = await editor.SendAsync(editArtist, ct);
      Assert.Equal(HttpStatusCode.OK, editResponse.StatusCode);
      var updated = Assert.Single(await Read<CatalogArtist[]>(editor, $"{root}/artists", ct), a => a.Id == localArtist);
      Assert.Equal(edited.Color, updated.Color);
      Assert.Equal(edited.Name, updated.Name);
      Assert.False(updated.IsBand);
      Assert.Equal(edited.ImageUrl, updated.ImageUrl);
      Assert.Equal(created.Version + 1, updated.Version);

      Assert.DoesNotContain(await Read<CatalogArtist[]>(manager, $"{otherRoot}/artists", ct), a => a.Id == localArtist);
      Assert.Equal(HttpStatusCode.NotFound, (await Post(manager, $"{otherRoot}/performances",
        performance with { StageId = other.Id.Value, ArtistIds = [localArtist] }, Guid.NewGuid(), ct)).StatusCode);
      using var reviewer = customer.CreateClient();
      Authenticate(reviewer, Guid.NewGuid(), signingKey, "User", "cozy.customer");
      Assert.Equal(HttpStatusCode.Forbidden, (await reviewer.PostAsJsonAsync($"api/v1/admin/artists/{localArtist}/approve", new ApproveArtist(updated.Version), ct)).StatusCode);
      Authenticate(reviewer, Guid.NewGuid(), signingKey, "Admin", "cozy.customer");
      Assert.Contains(await Read<CatalogArtist[]>(reviewer, "api/v1/admin/artists/pending", ct), a => a.Id == localArtist);
      Assert.Equal(HttpStatusCode.OK, (await reviewer.PostAsJsonAsync($"api/v1/admin/artists/{localArtist}/approve", new ApproveArtist(updated.Version), ct)).StatusCode);
      Assert.Contains(await Read<CatalogArtist[]>(manager, $"{otherRoot}/artists", ct), a => a.Id == localArtist && a.IsReviewed);
      var key = Guid.NewGuid();
      var legacySave = JsonSerializer.SerializeToNode(performance, JsonSerializerOptions.Web)!.AsObject();
      legacySave["publish"] = false;
      using var obsolete = await Post(manager, $"{root}/performances", legacySave, Guid.NewGuid(), ct);
      Assert.Equal(HttpStatusCode.BadRequest, obsolete.StatusCode);
      var past = performance with { Date = day.AddDays(-1), RepeatThrough = null, Title = "Previous night" };
      using var pastCalendar = await Post(publisher, $"{root}/performances", past, Guid.NewGuid(), ct);
      Assert.Equal(HttpStatusCode.Conflict, pastCalendar.StatusCode);
      using var pastGig = await publisher.PostAsJsonAsync($"{root}/gigs", past, ct);
      Assert.Equal(HttpStatusCode.Conflict, pastGig.StatusCode);
      Assert.Empty((await Read<GetVenueScheduleResponse>(publicApi, storefront, ct)).Gigs);
      using var deniedCreate = await Post(editor, $"{root}/performances", performance, key, ct);
      Assert.Equal(HttpStatusCode.Forbidden, deniedCreate.StatusCode);
      var first = await Send(publisher, $"{root}/performances", performance, key, ct);
      var replay = await Send(publisher, $"{root}/performances", performance, key, ct);
      Assert.Equal(first, replay);
      Assert.Equal(2, first.Length);
      var foreign = await editor.GetAsync($"{otherRoot}/performances", ct);
      Assert.Equal(HttpStatusCode.Forbidden, foreign.StatusCode);

      using var competing = await Post(manager, $"{root}/performances", performance with { RepeatThrough = null }, Guid.NewGuid(), ct);
      Assert.Equal(HttpStatusCode.Conflict, competing.StatusCode);
      var winner = first[0];
      Assert.Equal(HttpStatusCode.Conflict, (await Post(publisher, $"{root}/performances", performance with { Title = "Different request" }, key, ct)).StatusCode);
      var saved = await Read<GetVenueScheduleResponse>(publicApi, storefront, ct);
      Assert.Equal(first, saved.Gigs.Select(g => g.Id));
      Assert.All(saved.Gigs, g => Assert.Equal("Published", g.Status));
      var show = saved.Gigs[0];
      Assert.Equal(winner, show.Id);
      Assert.Equal("Midnight Trio", show.Title);
      Assert.True(show.EndsNextDay);
      Assert.DoesNotContain("Private load-in", await publicApi.GetStringAsync(storefront, ct));
      Assert.Equal(winner, Assert.Single((await Read<SearchRadarResponse>(publicApi, radar, ct)).Events).Id);

      var overlap = performance with { Date = day.AddDays(1), StartsAt = new(0, 30), EndsAt = new(1, 30), RepeatThrough = null };
      using var stageConflict = await Post(manager, $"{root}/performances", overlap with { ArtistIds = [localArtist] }, Guid.NewGuid(), ct);
      Assert.Equal(HttpStatusCode.Conflict, stageConflict.StatusCode);
      Assert.Equal("Another performance is scheduled on this stage at that time.", (await stageConflict.Content.ReadFromJsonAsync<ApiResponse<MutationResult>>(ct))?.Message);
      var secondStage = Assert.Single(await Send(editor, $"{root}/stages", new AddStage("Rooftop"), Guid.NewGuid(), ct));
      using var artistConflict = await Post(manager, $"{root}/performances", overlap with { StageId = secondStage, ArtistIds = [localArtist, artist.Id.Value] }, Guid.NewGuid(), ct);
      Assert.Equal(HttpStatusCode.Conflict, artistConflict.StatusCode);
      Assert.Equal("An artist is already scheduled at this venue at that time.", (await artistConflict.Content.ReadFromJsonAsync<ApiResponse<MutationResult>>(ct))?.Message);
      using var nextDayConflict = await Post(manager, $"{root}/performances", overlap with
      {
        Date = day,
        StartsNextDay = true,
        StageId = secondStage
      }, Guid.NewGuid(), ct);
      Assert.Equal(HttpStatusCode.Conflict, nextDayConflict.StatusCode);
      using var legacyConflict = await manager.PostAsJsonAsync($"{root}/gigs", new
      {
        Date = day,
        StartsAt = new TimeOnly(23, 45),
        EndsAt = new TimeOnly(0, 15),
        Title = "Legacy booking",
        ArtistIds = new[] { artist.Id.Value }
      }, ct);
      Assert.Equal(HttpStatusCode.Conflict, legacyConflict.StatusCode);
      await Send(manager, $"{root}/performances", overlap with { StageId = secondStage, ArtistIds = [localArtist] }, Guid.NewGuid(), ct);
      await Send(manager, $"{otherRoot}/performances", overlap with { StageId = other.Id.Value }, Guid.NewGuid(), ct);
      await Send(manager, $"{root}/performances", overlap with { StartsAt = new(1, 0), EndsAt = new(2, 0) }, Guid.NewGuid(), ct);
      var cancelPath = $"{root}/performances/{winner}/cancel?version=1";
      using var deniedCancel = await Post(editor, cancelPath, null, Guid.NewGuid(), ct);
      Assert.Equal(HttpStatusCode.Forbidden, deniedCancel.StatusCode);
      using var staleCancel = await Post(manager, $"{root}/performances/{winner}/cancel?version=0", null, Guid.NewGuid(), ct);
      Assert.Equal(HttpStatusCode.Conflict, staleCancel.StatusCode);
      var cancelKey = Guid.NewGuid();
      var booking = new PromotionReservation
      {
        VenueId = venue.Id.Value,
        GigId = winner,
        UserId = Guid.NewGuid(),
        Status = ReservationStatus.Confirmed,
        RequestKey = Guid.NewGuid()
      };
      db.Add(booking);
      await db.SaveChangesAsync(ct);
      await Send(manager, cancelPath, null, cancelKey, ct);
      await Send(manager, cancelPath, null, cancelKey, ct);
      var schedule = await Read<GetVenueScheduleResponse>(publicApi, storefront, ct);
      Assert.Contains(schedule.Gigs, g => g.Id == winner && g.Status == "Cancelled");
      Assert.DoesNotContain((await Read<SearchRadarResponse>(publicApi, radar, ct)).Events, e => e.Id == winner);
      Assert.Equal(1, await db.Set<ClubAuditEntry>().CountAsync(a => a.EntityId == winner && a.Action == "performance.cancel", ct));
      // A cancelled performance releases its stage and artists even with an outstanding customer follow-up.
      await Send(manager, $"{root}/performances", performance with { RepeatThrough = null, Color = null }, Guid.NewGuid(), ct);
      var followUp = Assert.Single(await Read<CancellationFollowUp[]>(manager, $"{root}/performances/{winner}/follow-ups", ct));
      Assert.Equal(booking.Id, followUp.ReservationId);
      Assert.Equal(ReservationStatus.Confirmed, (await db.Set<PromotionReservation>().AsNoTracking().SingleAsync(r => r.Id == booking.Id, ct)).Status);

      var calendar = await Read<CalendarView>(editor, $"{root}/performances?from=2026-11-23&to=2026-12-30", ct);
      var historical = Assert.Single(calendar.Performances, g => g.Id == archived.Id.Value);
      Assert.Equal("Archived", historical.Status);
      var historicalPath = $"{root}/performances/{historical.Id}";
      using var historicalCopy = await Post(manager, $"{historicalPath}/copy", new CopyPerformance(day.AddDays(4), historical.Version), Guid.NewGuid(), ct);
      Assert.Equal(HttpStatusCode.Conflict, historicalCopy.StatusCode);
      using var historicalCancel = await Post(manager, $"{historicalPath}/cancel?version={historical.Version}", null, Guid.NewGuid(), ct);
      Assert.Equal(HttpStatusCode.Conflict, historicalCancel.StatusCode);
      using var historicalEdit = new HttpRequestMessage(HttpMethod.Put, historicalPath)
      {
        Content = JsonContent.Create(performance with { Date = day.AddDays(4), RepeatThrough = null, Version = historical.Version })
      };
      historicalEdit.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
      using var historicalEditResponse = await manager.SendAsync(historicalEdit, ct);
      Assert.Equal(HttpStatusCode.Conflict, historicalEditResponse.StatusCode);
      var weekWithArchive = new CopyWeek(day, day.AddDays(21));
      var activeCopies = await Send(publisher, $"{root}/performances/copy-week", weekWithArchive, Guid.NewGuid(), ct);
      Assert.Equal(calendar.Performances.Count(p => p.Date < day.AddDays(7) && p.Status == "Published"), activeCopies.Length);
      var copiedServiceWeek = await Read<GetVenueScheduleResponse>(publicApi, $"{storefront}?from=2026-12-14&to=2026-12-20", ct);
      Assert.Equal(activeCopies.Order(), copiedServiceWeek.Gigs.Select(g => g.Id).Order());
      Assert.DoesNotContain(copiedServiceWeek.Gigs, g => g.Title == archived.Title);
      var source = calendar.Performances.Single(g => g.Id == first[1]);
      var week = new CopyWeek(day.AddDays(7), day.AddDays(14));
      var weekKey = Guid.NewGuid();
      using var deniedWeek = await Post(editor, $"{root}/performances/copy-week", week, weekKey, ct);
      Assert.Equal(HttpStatusCode.Forbidden, deniedWeek.StatusCode);
      var clones = await Send(publisher, $"{root}/performances/copy-week", week, weekKey, ct);
      Assert.Equal(clones, await Send(publisher, $"{root}/performances/copy-week", week, weekKey, ct));
      var copies = await Read<CalendarView>(editor, $"{root}/performances?from=2026-12-07&to=2026-12-13", ct);
      var clone = Assert.Single(copies.Performances, p => clones.Contains(p.Id));
      Assert.Equal("Published", clone.Status);
      Assert.Equal(performance.Color, clone.Color);
      var copyRequest = new CopyPerformance(clone.Date.AddDays(1), source.Version);
      var copyPath = $"{root}/performances/{source.Id}/copy";
      using var deniedCopy = await Post(editor, copyPath, copyRequest, Guid.NewGuid(), ct);
      Assert.Equal(HttpStatusCode.Forbidden, deniedCopy.StatusCode);
      using var copyConflict = await Post(manager, copyPath, new CopyPerformance(clone.Date, source.Version), Guid.NewGuid(), ct);
      Assert.Equal(HttpStatusCode.Conflict, copyConflict.StatusCode);
      var copyKey = Guid.NewGuid();
      var singleCopy = Assert.Single(await Send(publisher, copyPath, copyRequest, copyKey, ct));
      Assert.Equal(singleCopy, Assert.Single(await Send(publisher, copyPath, copyRequest, copyKey, ct)));
      var publicCopies = (await Read<GetVenueScheduleResponse>(publicApi, $"{storefront}?from=2026-12-07&to=2026-12-13", ct)).Gigs;
      Assert.Equal(new[] { clone.Id, singleCopy }, publicCopies.Select(g => g.Id));
      Assert.All(publicCopies, g => Assert.Equal("Published", g.Status));

      var race = performance with { Date = clone.Date.AddDays(2), RepeatThrough = null, Color = null };
      var raceResults = await Task.WhenAll(Post(manager, $"{root}/performances", race, Guid.NewGuid(), ct),
        Post(manager, $"{root}/performances", race with { StageId = secondStage }, Guid.NewGuid(), ct));
      Assert.Single(raceResults, response => response.IsSuccessStatusCode);
      Assert.Single(raceResults, response => response.StatusCode == HttpStatusCode.Conflict);
      var raceDay = race.Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
      Assert.Null(Assert.Single((await Read<CalendarView>(editor, $"{root}/performances?from={raceDay}&to={raceDay}", ct)).Performances).Color);
      var versions = await Read<PerformanceVersion[]>(editor, $"{root}/performances/{source.Id}/occurrences", ct);
      var edit = performance with
      {
        Date = source.Date,
        StartsAt = new(22, 0),
        ThisAndFollowing = true,
        RepeatThrough = null,
        ExpectedOccurrences = versions,
        Version = source.Version
      };
      async Task<HttpResponseMessage> Update(HttpClient client)
      {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"{root}/performances/{source.Id}") { Content = JsonContent.Create(edit) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await client.SendAsync(request, ct);
      }
      Assert.Equal(HttpStatusCode.Forbidden, (await Update(editor)).StatusCode);
      Assert.Equal(HttpStatusCode.OK, (await Update(publisher)).StatusCode);
      Assert.Equal(HttpStatusCode.Conflict, (await Update(publisher)).StatusCode);
      Assert.Equal(edit.StartsAt, Assert.Single((await Read<GetVenueScheduleResponse>(publicApi, storefront, ct)).Gigs, g => g.Id == source.Id).StartsAt);
      await VerifySeriesMove(manager, root, performance, ct);
      await VerifyMidnightLock(manager, root, performance, clock, ct);
      await VerifyArtistDeletion(manager, root, otherRoot, genre.Id.Value, performance, ct);
    }
    finally
    {
      media.Delete(true);
      await db.Database.EnsureDeletedAsync(CancellationToken.None);
    }
  }

  private static async Task VerifyArtistDeletion(HttpClient manager, string root, string otherRoot, Guid genre, PerformanceDetails performance, CancellationToken ct)
  {
    async Task<HttpStatusCode> Delete(string venueRoot, Guid id, int version, Guid key)
    {
      using var request = new HttpRequestMessage(HttpMethod.Delete, $"{venueRoot}/artists/{id}?version={version}");
      request.Headers.Add("Idempotency-Key", key.ToString());
      using var response = await manager.SendAsync(request, ct);
      return response.StatusCode;
    }

    var details = new ArtistDetails("Guest pianist", false, null, [genre]);
    var id = Assert.Single(await Send(manager, $"{root}/artists", details, Guid.NewGuid(), ct));
    var artist = Assert.Single(await Read<CatalogArtist[]>(manager, $"{root}/artists", ct), a => a.Id == id);
    Assert.Equal(HttpStatusCode.NotFound, await Delete(otherRoot, id, artist.Version, Guid.NewGuid()));
    Assert.Equal(HttpStatusCode.Conflict, await Delete(root, id, artist.Version + 1, Guid.NewGuid()));
    var key = Guid.NewGuid();
    Assert.Equal(HttpStatusCode.OK, await Delete(root, id, artist.Version, key));
    Assert.Equal(HttpStatusCode.OK, await Delete(root, id, artist.Version, key));
    Assert.DoesNotContain(await Read<CatalogArtist[]>(manager, $"{root}/artists", ct), a => a.Id == id);

    var linked = Assert.Single(await Send(manager, $"{root}/artists", details, Guid.NewGuid(), ct));
    var show = performance with { Date = new DateOnly(2027, 3, 1), ArtistIds = [linked], RepeatThrough = null };
    Assert.Single(await Send(manager, $"{root}/performances", show, Guid.NewGuid(), ct));
    var linkedArtist = Assert.Single(await Read<CatalogArtist[]>(manager, $"{root}/artists", ct), a => a.Id == linked);
    Assert.Equal(HttpStatusCode.Conflict, await Delete(root, linked, linkedArtist.Version, Guid.NewGuid()));
  }

  private static async Task VerifyMidnightLock(HttpClient manager, string root, PerformanceDetails performance, TestClock clock, CancellationToken ct)
  {
    var night = new DateOnly(2026, 12, 3);
    var details = performance with { Date = night, RepeatThrough = null };
    var show = Assert.Single(await Send(manager, $"{root}/performances", details, Guid.NewGuid(), ct));
    clock.Now = new DateTimeOffset(2026, 12, 3, 17, 0, 0, TimeSpan.Zero); // Midnight in Bangkok.

    async Task AssertLocked(HttpResponseMessage response)
    {
      using (response)
      {
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("Past calendar dates are read-only.", (await response.Content.ReadFromJsonAsync<ApiResponse<MutationResult>>(ct))?.Message);
      }
    }

    await AssertLocked(await Post(manager, $"{root}/performances", details, Guid.NewGuid(), ct));
    await AssertLocked(await manager.PostAsJsonAsync($"{root}/gigs", details with { Title = "Previous day" }, ct));
    await AssertLocked(await Post(manager, $"{root}/performances/{show}/cancel?version=1", null, Guid.NewGuid(), ct));
    await AssertLocked(await Post(manager, $"{root}/performances/{show}/copy", new CopyPerformance(night, 1), Guid.NewGuid(), ct));
    using var edit = new HttpRequestMessage(HttpMethod.Put, $"{root}/performances/{show}")
    {
      Content = JsonContent.Create(details with { Date = night.AddDays(1), Version = 1 })
    };
    edit.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
    await AssertLocked(await manager.SendAsync(edit, ct));

    // Its service date is yesterday, but this set starts on today's calendar, after the previous show.
    var today = details with { StartsNextDay = true, StartsAt = new(1, 0), EndsAt = new(2, 0) };
    Assert.Single(await Send(manager, $"{root}/performances", today, Guid.NewGuid(), ct));
    Assert.Single(await Send(manager, $"{root}/performances/{show}/copy", new CopyPerformance(night.AddDays(1), 1), Guid.NewGuid(), ct));
  }

  private static async Task VerifySeriesMove(HttpClient manager, string root, PerformanceDetails performance, CancellationToken ct)
  {
    var start = new DateOnly(2027, 1, 4);
    var data = performance with { Date = start, RepeatThrough = start.AddDays(14) };
    var ids = await Send(manager, $"{root}/performances", data, Guid.NewGuid(), ct);
    var versions = await Read<PerformanceVersion[]>(manager, $"{root}/performances/{ids[0]}/occurrences", ct);
    var move = data with
    {
      Date = start.AddDays(7),
      RepeatThrough = null,
      ThisAndFollowing = true,
      Version = versions[0].Version,
      ExpectedOccurrences = versions
    };

    async Task<HttpStatusCode> Move()
    {
      using var request = new HttpRequestMessage(HttpMethod.Put, $"{root}/performances/{ids[0]}") { Content = JsonContent.Create(move) };
      request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
      using var response = await manager.SendAsync(request, ct);
      return response.StatusCode;
    }

    var blocked = await Send(manager, $"{root}/performances", performance with { Date = start.AddDays(21), RepeatThrough = null }, Guid.NewGuid(), ct);
    Assert.Equal(HttpStatusCode.Conflict, await Move());
    Assert.Equal(versions, await Read<PerformanceVersion[]>(manager, $"{root}/performances/{ids[0]}/occurrences", ct));
    await Send(manager, $"{root}/performances/{blocked[0]}/cancel?version=1", null, Guid.NewGuid(), ct);
    Assert.Equal(HttpStatusCode.OK, await Move());
    var calendar = await Read<CalendarView>(manager, $"{root}/performances?from=2027-01-04&to=2027-01-31", ct);
    Assert.Equal(new[] { start.AddDays(7), start.AddDays(14), start.AddDays(21) }, calendar.Performances.Where(p => p.Status == "Published").Select(p => p.Date));
    Assert.Contains(calendar.Performances, p => p.Id == blocked[0] && p.Status == "Cancelled");
  }

  private static async Task VerifyBookingBanner(HttpClient manager, HttpClient restricted, HttpClient publicApi, Guid venue, CancellationToken ct)
  {
    var path = $"api/v1/club/venues/{venue}/booking-settings";
    var publicVenue = new GetVenueQuery(venue).Path;
    var team = await Read<ClubTeam>(manager, $"api/v1/club/venues/{venue}/staff", ct);
    var owner = Assert.Single(team.Roles, role => role.Name == "Owner");
    using var grant = await manager.PatchAsJsonAsync($"api/v1/club/venues/{venue}/roles/{owner.Id}",
      new EditClubRole(owner.Version, new() { [ClubPermission.BookingSettingsManage] = true }), ct);
    grant.EnsureSuccessStatusCode();
    var settings = await Read<BookingSettings>(manager, path, ct);
    settings = settings with { PolicyText = "Bring your reservation." };
    var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGP4z8AAAAMBAQDJ/pLvAAAAAElFTkSuQmCC");
    async Task<HttpResponseMessage> Upload(HttpClient client, byte[] bytes)
    {
      using var form = new MultipartFormDataContent();
      form.Add(JsonContent.Create(settings), "settings");
      form.Add(new ByteArrayContent(bytes), "image", "banner.png");
      return await client.PutAsync($"{path}/with-cover", form, ct);
    }

    using var denied = await Upload(restricted, png);
    Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    using var invalid = await Upload(manager, png[..8]);
    Assert.Equal(HttpStatusCode.UnprocessableEntity, invalid.StatusCode);
    using var upload = await Upload(manager, png);
    upload.EnsureSuccessStatusCode();
    using var stale = await Upload(manager, png);
    Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
    settings = await Read<BookingSettings>(manager, path, ct);
    var cover = (await Read<GetVenueResponse>(publicApi, publicVenue, ct)).CoverImageUrl;
    Assert.Equal(new Uri(publicApi.BaseAddress!, settings.CoverImageUrl!).AbsoluteUri, cover);
    Assert.Equal(png, await publicApi.GetByteArrayAsync(cover, ct));
    using var retain = await manager.PutAsJsonAsync(path, settings with { PartyLimit = 9 }, ct);
    retain.EnsureSuccessStatusCode();
    settings = await Read<BookingSettings>(manager, path, ct);
    Assert.Equal(cover, (await Read<GetVenueResponse>(publicApi, publicVenue, ct)).CoverImageUrl);
    const string external = "https://example.com/venue-banner.jpg";
    using var link = await manager.PutAsJsonAsync(path, settings with { CoverImageUrl = external }, ct);
    link.EnsureSuccessStatusCode();
    Assert.Equal(external, (await Read<GetVenueResponse>(publicApi, publicVenue, ct)).CoverImageUrl);
    settings = await Read<BookingSettings>(manager, path, ct);
    using var remove = await manager.PutAsJsonAsync(path, settings with { CoverImageUrl = null }, ct);
    remove.EnsureSuccessStatusCode();
    Assert.Null((await Read<GetVenueResponse>(publicApi, publicVenue, ct)).CoverImageUrl);
  }

  private static async Task VerifyArtistUpload(HttpClient editor, HttpClient publicClub, HttpClient publicApi, string root, string otherRoot,
    ArtistDetails details, string media, CancellationToken ct)
  {
    var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGP4z8AAAAMBAQDJ/pLvAAAAAElFTkSuQmCC");
    var jpeg = Convert.FromBase64String("/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAAgGBgcGBQgHBwcJCQgKDBQNDAsLDBkSEw8UHRofHh0aHBwgJC4nICIsIxwcKDcpLDAxNDQ0Hyc5PTgyPC4zNDL/2wBDAQkJCQwLDBgNDRgyIRwhMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjL/wAARCAABAAEDASIAAhEBAxEB/8QAFQABAQAAAAAAAAAAAAAAAAAAAAb/xAAUEAEAAAAAAAAAAAAAAAAAAAAA/8QAFQEBAQAAAAAAAAAAAAAAAAAABgf/xAAUEQEAAAAAAAAAAAAAAAAAAAAA/9oADAMBAAIRAxEAPwCLAGVxf//Z");
    var key = Guid.NewGuid();
    async Task<HttpResponseMessage> Upload(string route, ArtistDetails artist, byte[] photo, Guid attempt, HttpMethod? method = null)
    {
      using var request = new HttpRequestMessage(method ?? HttpMethod.Post, route);
      var form = new MultipartFormDataContent();
      request.Content = form;
      form.Add(new StringContent(JsonSerializer.Serialize(artist)), "details");
      form.Add(new ByteArrayContent(photo), "image", "photo.png");
      request.Headers.Add("Idempotency-Key", attempt.ToString());
      return await editor.SendAsync(request, ct);
    }

    var path = $"{root}/artists";
    using var apiDescription = await publicClub.GetAsync("/openapi/v1.json", ct);
    Assert.Equal(HttpStatusCode.OK, apiDescription.StatusCode);
    using var document = JsonDocument.Parse(await apiDescription.Content.ReadAsStringAsync(ct));
    var artistRequest = document.RootElement.GetProperty("paths").GetProperty("/api/v1/club/venues/{venueId}/artists")
      .GetProperty("post").GetProperty("requestBody").GetProperty("content");
    Assert.True(artistRequest.TryGetProperty("application/json", out _), artistRequest.ToString());
    Assert.True(artistRequest.TryGetProperty("multipart/form-data", out _), artistRequest.ToString());
    using var invalid = await Upload(path, details, png[..8], key);
    Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    Assert.False((await invalid.Content.ReadFromJsonAsync<ApiResponse<MutationResult>>(ct))!.Success);
    using var oversized = await Upload(path, details, new byte[ArtistImageUpload.MaxBytes + 1], key);
    Assert.Equal(HttpStatusCode.BadRequest, oversized.StatusCode);
    using var denied = await Upload($"{otherRoot}/artists", details, png, key);
    Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    using var missingGenre = await Upload(path, details with { GenreIds = [] }, png, key);
    Assert.Equal(HttpStatusCode.BadRequest, missingGenre.StatusCode);
    Assert.Empty(Directory.GetFiles(media, "*", SearchOption.AllDirectories));

    using var upload = await Upload(path, details, png, key);
    Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
    var id = Assert.Single((await upload.Content.ReadFromJsonAsync<ApiResponse<MutationResult>>(ct))!.Data!.Ids);
    using var replay = await Upload(path, details, png, key);
    Assert.Equal(id, Assert.Single((await replay.Content.ReadFromJsonAsync<ApiResponse<MutationResult>>(ct))!.Data!.Ids));
    using var different = await Upload(path, details, jpeg, key);
    Assert.Equal(HttpStatusCode.Conflict, different.StatusCode);
    var created = Assert.Single(await Read<CatalogArtist[]>(editor, path, ct), a => a.Id == id);
    Assert.StartsWith("/media/artists/", created.ImageUrl);
    using var image = await publicApi.GetAsync(created.ImageUrl, ct);
    Assert.Equal("image/png", image.Content.Headers.ContentType?.MediaType);
    Assert.Equal(png, await image.Content.ReadAsByteArrayAsync(ct));
    Assert.Equal(png, await publicClub.GetByteArrayAsync(created.ImageUrl, ct));
    Assert.Single(Directory.GetFiles(media, "*", SearchOption.AllDirectories));

    using var stale = await Upload($"{path}/{id}", details with { Version = created.Version - 1 },
      jpeg, Guid.NewGuid(), HttpMethod.Put);
    Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
    Assert.Single(Directory.GetFiles(media, "*", SearchOption.AllDirectories));
    using var edit = await Upload($"{path}/{id}", details with { Version = created.Version, Name = "Edited artist" },
      jpeg, Guid.NewGuid(), HttpMethod.Put);
    Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
    var edited = Assert.Single(await Read<CatalogArtist[]>(editor, path, ct), a => a.Id == id);
    Assert.EndsWith(".jpg", edited.ImageUrl);
    using var updatedImage = await publicClub.GetAsync(edited.ImageUrl, ct);
    Assert.Equal("image/jpeg", updatedImage.Content.Headers.ContentType?.MediaType);
    Assert.Equal(jpeg, await updatedImage.Content.ReadAsByteArrayAsync(ct));
    Assert.Equal("Edited artist", edited.Name);
    using var forged = await Post(editor, path, details with { ImageUrl = created.ImageUrl }, Guid.NewGuid(), ct);
    Assert.Equal(HttpStatusCode.BadRequest, forged.StatusCode);

    using var retain = new HttpRequestMessage(HttpMethod.Put, $"{path}/{id}")
    {
      Content = JsonContent.Create(details with { Version = edited.Version, ImageUrl = edited.ImageUrl })
    };
    retain.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
    using var retained = await editor.SendAsync(retain, ct);
    Assert.Equal(HttpStatusCode.OK, retained.StatusCode);
    Assert.Equal(edited.ImageUrl, Assert.Single(await Read<CatalogArtist[]>(editor, path, ct), a => a.Id == id).ImageUrl);
  }

  private static void Authenticate(HttpClient client, Guid id, SymmetricSecurityKey key, string role = "Store", string audience = "cozy.club")
  {
    var jwt = new JwtSecurityToken("calendar-test", audience, [new Claim("sub", id.ToString()), new Claim("role", role)],
      expires: DateTime.UtcNow.AddHours(1), signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(jwt));
  }

  private static async Task<T> Read<T>(HttpClient client, string path, CancellationToken ct)
  {
    var response = await client.GetFromJsonAsync<ApiResponse<T>>(path, ct);
    Assert.True(response?.Success);
    return response!.Data!;
  }

  private static async Task<HttpResponseMessage> Post(HttpClient client, string path, object? data, Guid key, CancellationToken ct)
  {
    using var req = new HttpRequestMessage(HttpMethod.Post, path);
    req.Headers.Add("Idempotency-Key", key.ToString());
    if (data != null)
    {
      req.Content = JsonContent.Create(data);
    }

    return await client.SendAsync(req, ct);
  }

  private static async Task<Guid[]> Send(HttpClient client, string path, object? data, Guid key, CancellationToken ct)
  {
    using var response = await Post(client, path, data, key, ct);
    Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode} {await response.Content.ReadAsStringAsync(ct)}");
    return (await response.Content.ReadFromJsonAsync<ApiResponse<MutationResult>>(ct))!.Data!.Ids.ToArray();
  }
}
