namespace Cozy.Infrastructure.Persistence;

/// <summary>
/// Development bootstrap: apply the EF migrations and seed a small demo graph so the mobile apps
/// have something to render before auth/SMS is wired. The graph mirrors the radar feature: six
/// genres, five Thonglor–Ekkamai venues with real-ish coordinates, six artists with portrait URLs,
/// six gigs tonight (some running past midnight) and their ticket types. Two more venues without
/// performances exercise radius-only discovery on both new and previously seeded development databases.
/// </summary>
public static class DatabaseBootstrap
{
  private static readonly Dictionary<string, string> DemoArtistPhotoIds = new()
  {
    ["landokmai"] = "1517230878791-4d28214057c2",
    ["dept"] = "1524650359799-842906ca1c06",
    ["soft-sunday"] = "1511192336575-5a79af67a629",
    ["after-hours"] = "1470225620780-dba8ba36b745",
    ["midnight-owls"] = "1493225457124-a3eb161ffa5f",
    ["yew"] = "1501612780327-45045538702b",
  };

  private static string DemoArtistPhoto(string slug) =>
    $"https://images.unsplash.com/photo-{DemoArtistPhotoIds[slug]}?w=320&h=320&fit=crop&crop=faces";

  public static async Task EnsureDatabaseAndSeedAsync(this IServiceProvider services)
  {
    using var scope = services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<CozyDbContext>();

    await dbContext.Database.MigrateAsync();

    var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
    var clock = scope.ServiceProvider.GetRequiredService<TimeProvider>();
    await unitOfWork.ExecuteInTransactionAsync(async () =>
    {
      await dbContext.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(hashtextextended('cozy-development-seed', 0))");
      await SeedMusicDemoAsync(unitOfWork, clock);
      await SeedRadarVenuesAsync(unitOfWork);
      return await unitOfWork.SaveChangesAsync();
    }, CancellationToken.None);
  }

  private static async Task SeedMusicDemoAsync(IUnitOfWork unitOfWork, TimeProvider clock)
  {
    var venues = unitOfWork.Repository<Venue>();
    if (await venues.Query().AnyAsync())
    {
      await RefreshDemoArtistPhotosAsync(unitOfWork);
      return;
    }

    var genres = new[]
    {
      Genre.Create("indie", "Indie", 1),
      Genre.Create("jazz", "Jazz", 2),
      Genre.Create("electronic", "Electronic", 3),
      Genre.Create("hiphop", "Hip-hop", 4),
      Genre.Create("rock", "Rock", 5),
      Genre.Create("acoustic", "Acoustic", 6)
    };

    var genreIds = genres.ToDictionary(genre => genre.Slug, genre => genre.Id.Value);

    var moonOwner = RegisterOwner("+66890000001", "MOON Bar");
    var somewhereOwner = RegisterOwner("+66890000002", "SOMEWHERE");
    var noirOwner = RegisterOwner("+66890000003", "NOIR Listening Room");
    var room404Owner = RegisterOwner("+66890000004", "ROOM 404");
    var ekkamaiVinylOwner = RegisterOwner("+66890000005", "EKKAMAI VINYL");

    var moonBar = Venue.Create(
      "MOON Bar",
      "Soi Thonglor 10, Sukhumvit 55, Bangkok",
      13.7371,
      100.5827,
      moonOwner.Id.Value,
      [genreIds["indie"], genreIds["rock"], genreIds["acoustic"]],
      "ทองหล่อ");

    var somewhere = Venue.Create(
      "SOMEWHERE",
      "Soi Ekkamai 10, Sukhumvit 63, Bangkok",
      13.7301,
      100.5853,
      somewhereOwner.Id.Value,
      [genreIds["indie"], genreIds["electronic"]],
      "เอกมัย");

    var noir = Venue.Create(
      "NOIR Listening Room",
      "Soi Thonglor 13, Sukhumvit 55, Bangkok",
      13.7388,
      100.5832,
      noirOwner.Id.Value,
      [genreIds["jazz"], genreIds["acoustic"]],
      "ทองหล่อ");

    var room404 = Venue.Create(
      "ROOM 404",
      "Soi Ekkamai 6, Sukhumvit 63, Bangkok",
      13.7284,
      100.5838,
      room404Owner.Id.Value,
      [genreIds["electronic"], genreIds["hiphop"]],
      "เอกมัย");

    var ekkamaiVinyl = Venue.Create(
      "EKKAMAI VINYL",
      "Soi Ekkamai 12, Sukhumvit 63, Bangkok",
      13.7330,
      100.5900,
      ekkamaiVinylOwner.Id.Value,
      [genreIds["hiphop"], genreIds["rock"]],
      "เอกมัย");

    var landokmai = Artist.Create(
      "LANDOKMAI",
      isBand: true,
      [genreIds["indie"], genreIds["acoustic"]],
      "Bangkok indie-pop four-piece.",
      DemoArtistPhoto("landokmai"));

    var dept = Artist.Create(
      "DEPT",
      isBand: true,
      [genreIds["indie"], genreIds["electronic"]],
      "Dream-pop duo that saves its softest songs for late sets.",
      DemoArtistPhoto("dept"));

    var softSunday = Artist.Create(
      "Soft Sunday",
      isBand: true,
      [genreIds["jazz"], genreIds["acoustic"]],
      "Slow jazz for slow Sundays.",
      DemoArtistPhoto("soft-sunday"));

    var afterHours = Artist.Create(
      "AFTER HOURS",
      isBand: false,
      [genreIds["electronic"], genreIds["hiphop"]],
      "Resident selector for the small hours.",
      DemoArtistPhoto("after-hours"));

    var midnightOwls = Artist.Create(
      "The Midnight Owls",
      isBand: true,
      [genreIds["rock"], genreIds["indie"]],
      "Bangkok based indie rock band.",
      DemoArtistPhoto("midnight-owls"));

    var yew = Artist.Create(
      "YEW",
      isBand: false,
      [genreIds["hiphop"], genreIds["indie"]],
      "Rapper and producer from Ekkamai.",
      DemoArtistPhoto("yew"));

    // Gigs after midnight and before 04:00 belong to the previous service date.
    var tonight = PerformanceTime.ServiceDate(clock.GetUtcNow(), moonBar.TimeZoneId);

    var aLittleCloser = Gig.Schedule(
      moonBar.Id.Value,
      tonight,
      new TimeOnly(20, 0),
      new TimeOnly(22, 0),
      "A Little Closer",
      [landokmai.Id.Value]);

    var midnightOwlsNight = Gig.Schedule(
      moonBar.Id.Value,
      tonight,
      new TimeOnly(23, 0),
      new TimeOnly(1, 0),
      "Midnight Owls",
      [midnightOwls.Id.Value, yew.Id.Value]);

    var feelEverything = Gig.Schedule(
      somewhere.Id.Value,
      tonight,
      new TimeOnly(22, 0),
      new TimeOnly(0, 30),
      "Feel Everything",
      [dept.Id.Value]);

    var slowDown = Gig.Schedule(
      noir.Id.Value,
      tonight,
      new TimeOnly(19, 0),
      new TimeOnly(21, 0),
      "Slow Down, Stay Awhile",
      [softSunday.Id.Value]);

    var afterHoursNight = Gig.Schedule(
      room404.Id.Value,
      tonight,
      new TimeOnly(23, 30),
      new TimeOnly(2, 0),
      "After Hours",
      [afterHours.Id.Value]);

    var vinylNight = Gig.Schedule(
      ekkamaiVinyl.Id.Value,
      tonight,
      new TimeOnly(21, 0),
      new TimeOnly(23, 0),
      "Vinyl Night",
      [yew.Id.Value]);

    var closerGeneral = TicketType.Create(aLittleCloser.Id.Value, "General Admission", 450m, 200);
    var closerEarlyBird = TicketType.Create(aLittleCloser.Id.Value, "Early Bird", 350m, 50);
    var midnightStanding = TicketType.Create(midnightOwlsNight.Id.Value, "Standing", 500m, 150);
    var feelGeneral = TicketType.Create(feelEverything.Id.Value, "General Admission", 550m, 250);
    var feelVip = TicketType.Create(feelEverything.Id.Value, "VIP Balcony", 850m, 40);
    var afterHoursGeneral = TicketType.Create(afterHoursNight.Id.Value, "General Admission", 700m, 300);
    var afterHoursBackstage = TicketType.Create(afterHoursNight.Id.Value, "Backstage", 1200m, 30);
    var vinylGeneral = TicketType.Create(vinylNight.Id.Value, "General Admission", 400m, 120);
    // slowDown has no ticket types on purpose: the radar must report priceFrom = null (free entry).

    var post = Post.Publish(moonOwner.Id.Value, "LANDOKMAI — A Little Closer, tonight at MOON Bar.", moonBar.Id.Value);

    unitOfWork.Repository<Genre>().AddRange(genres);
    unitOfWork.Repository<User>().AddRange(moonOwner, somewhereOwner, noirOwner, room404Owner, ekkamaiVinylOwner);
    venues.AddRange(moonBar, somewhere, noir, room404, ekkamaiVinyl);
    unitOfWork.Repository<Artist>().AddRange(landokmai, dept, softSunday, afterHours, midnightOwls, yew);
    unitOfWork.Repository<Gig>().AddRange(aLittleCloser, midnightOwlsNight, feelEverything, slowDown, afterHoursNight, vinylNight);
    unitOfWork.Repository<TicketType>().AddRange(
      closerGeneral,
      closerEarlyBird,
      midnightStanding,
      feelGeneral,
      feelVip,
      afterHoursGeneral,
      afterHoursBackstage,
      vinylGeneral);
    unitOfWork.Repository<Post>().Add(post);
  }

  private static async Task SeedRadarVenuesAsync(IUnitOfWork unitOfWork)
  {
    // These venues have no gigs or offers. The dedicated demo owner also marks this seed on existing dev databases.
    const string demoPhone = "+66890000006";
    var users = unitOfWork.Repository<User>();
    if (await users.Query().AnyAsync(user => user.PhoneNumber == demoPhone))
    {
      return;
    }

    var owner = RegisterOwner(demoPhone, "Cozy Radar Demo");
    users.Add(owner);
    unitOfWork.Repository<Venue>().AddRange(
      Venue.Register("Soi Corner Café", "other", "Soi Thonglor 13, Bangkok", 13.7418, 100.5829, owner.Id.Value),
      Venue.Register("Phrom Phong Terrace", "bar", "Soi Sukhumvit 24, Bangkok", 13.7301, 100.5691, owner.Id.Value));
  }

  private static async Task RefreshDemoArtistPhotosAsync(IUnitOfWork unitOfWork)
  {
    var replacements = DemoArtistPhotoIds.Keys.ToDictionary(slug => $"https://picsum.photos/seed/{slug}/200", DemoArtistPhoto);
    var oldUrls = replacements.Keys.ToArray();
    var artists = unitOfWork.Repository<Artist>().Query();
    var originals = await artists.Where(a => a.SourceVenueId == null && a.Version == 1 && oldUrls.Contains(a.ImageUrl!))
      .Select(a => new { a.Id, a.ImageUrl }).ToListAsync();
    foreach (var original in originals)
    {
      var photo = replacements[original.ImageUrl!];
      await artists.Where(a => a.Id == original.Id && a.Version == 1 && a.ImageUrl == original.ImageUrl)
        .ExecuteUpdateAsync(set => set.SetProperty(a => a.ImageUrl, photo).SetProperty(a => a.Version, 2));
    }
  }

  private static User RegisterOwner(string phoneNumber, string displayName)
  {
    var owner = User.Register(phoneNumber, displayName, UserRole.Store);
    owner.Verify();
    return owner;
  }
}
