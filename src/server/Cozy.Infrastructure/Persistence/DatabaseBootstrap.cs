namespace Cozy.Infrastructure.Persistence;

/// <summary>
/// Development bootstrap: apply the EF migrations and seed a small demo graph so the mobile apps
/// have something to render before auth/SMS is wired. The graph mirrors the radar feature: six
/// genres, five Thonglor–Ekkamai venues with real-ish coordinates, six artists with portrait URLs,
/// six gigs tonight (some running past midnight) and their ticket types.
/// </summary>
public static class DatabaseBootstrap
{
  public static async Task EnsureDatabaseAndSeedAsync(this IServiceProvider services)
  {
    using var scope = services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<CozyDbContext>();

    await dbContext.Database.MigrateAsync();

    if (await dbContext.Venues.AnyAsync())
    {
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
      "https://picsum.photos/seed/landokmai/200");

    var dept = Artist.Create(
      "DEPT",
      isBand: true,
      [genreIds["indie"], genreIds["electronic"]],
      "Dream-pop duo that saves its softest songs for late sets.",
      "https://picsum.photos/seed/dept/200");

    var softSunday = Artist.Create(
      "Soft Sunday",
      isBand: true,
      [genreIds["jazz"], genreIds["acoustic"]],
      "Slow jazz for slow Sundays.",
      "https://picsum.photos/seed/soft-sunday/200");

    var afterHours = Artist.Create(
      "AFTER HOURS",
      isBand: false,
      [genreIds["electronic"], genreIds["hiphop"]],
      "Resident selector for the small hours.",
      "https://picsum.photos/seed/after-hours/200");

    var midnightOwls = Artist.Create(
      "The Midnight Owls",
      isBand: true,
      [genreIds["rock"], genreIds["indie"]],
      "Bangkok based indie rock band.",
      "https://picsum.photos/seed/midnight-owls/200");

    var yew = Artist.Create(
      "YEW",
      isBand: false,
      [genreIds["hiphop"], genreIds["indie"]],
      "Rapper and producer from Ekkamai.",
      "https://picsum.photos/seed/yew/200");

    // "Tonight" is the local calendar day the seed runs on; the radar window is [18:00, 04:00).
    var tonight = DateOnly.FromDateTime(DateTime.Now);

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

    dbContext.Genres.AddRange(genres);
    dbContext.Users.AddRange(moonOwner, somewhereOwner, noirOwner, room404Owner, ekkamaiVinylOwner);
    dbContext.Venues.AddRange(moonBar, somewhere, noir, room404, ekkamaiVinyl);
    dbContext.Artists.AddRange(landokmai, dept, softSunday, afterHours, midnightOwls, yew);
    dbContext.Gigs.AddRange(aLittleCloser, midnightOwlsNight, feelEverything, slowDown, afterHoursNight, vinylNight);
    dbContext.TicketTypes.AddRange(
      closerGeneral,
      closerEarlyBird,
      midnightStanding,
      feelGeneral,
      feelVip,
      afterHoursGeneral,
      afterHoursBackstage,
      vinylGeneral);
    dbContext.Posts.Add(post);

    await dbContext.SaveChangesAsync();

    static User RegisterOwner(string phoneNumber, string displayName)
    {
      var owner = User.Register(phoneNumber, displayName, UserRole.Store);
      owner.Verify();
      return owner;
    }
  }
}
