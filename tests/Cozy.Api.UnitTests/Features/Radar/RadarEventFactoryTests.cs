namespace Cozy.Server.UnitTests.Features.Radar;

using Cozy.Application.Features.Radar.SearchRadar;
using Cozy.Contracts.Features.Radar.SearchRadar;
using Cozy.Domain.Features.Artists;
using Cozy.Domain.Features.Gigs;
using Cozy.Domain.Features.Ticketing;
using Cozy.Domain.Features.Venues;
using Xunit;

public sealed class RadarEventFactoryTests
{
  private const double CenterLatitude = 13.7400;
  private const double CenterLongitude = 100.5820;

  /// <summary>
  /// The factory's Haversine uses R = 6371 km, so <c>2πR / 360</c> km per degree of latitude means a
  /// pure latitude offset of <c>LatitudeOffset(km)</c> degrees is exactly <c>km</c> away on a meridian.
  /// </summary>
  private const double KilometersPerDegreeOfLatitude = 2 * Math.PI * 6371.0 / 360.0;

  private static readonly Guid IndieGenre = Guid.Parse("00000000-0000-0000-0000-000000000001");
  private static readonly Guid TechnoGenre = Guid.Parse("00000000-0000-0000-0000-000000000002");
  private static readonly Guid JazzGenre = Guid.Parse("00000000-0000-0000-0000-000000000003");
  private static readonly Guid AmbientGenre = Guid.Parse("00000000-0000-0000-0000-000000000004");

  private static readonly DateOnly Tonight = new(2026, 3, 14);
  private static readonly DateOnly Tomorrow = new(2026, 3, 15);
  private static readonly DateTime WindowStart = new(2026, 3, 14, 18, 0, 0);
  private static readonly DateTime WindowEnd = new(2026, 3, 15, 4, 0, 0);
  private static readonly TimeOnly ShowStart = new(21, 0);
  private static readonly TimeOnly ShowEnd = new(23, 0);

  [Fact]
  public void Radius_filters_venues_by_distance()
  {
    var artist = CreateArtist("Radius Artist", IndieGenre);
    var nearVenue = CreateVenue("Near Bar", LatitudeOffset(0.1));
    var farVenue = CreateVenue("Far Bar", LatitudeOffset(30));
    var gigs = new[]
    {
      CreateGig(nearVenue, Tonight, ShowStart, ShowEnd, artist),
      CreateGig(farVenue, Tonight, ShowStart, ShowEnd, artist),
    };

    var withinRadius = Build([nearVenue, farVenue], gigs, [artist], radiusKm: 5);
    var withinRadiusEvent = Assert.Single(withinRadius);
    Assert.Equal(nearVenue.Id.Value, withinRadiusEvent.VenueId);
    Assert.Equal(0.1, withinRadiusEvent.DistanceKm);
    Assert.Equal(nearVenue.Latitude, withinRadiusEvent.Latitude);
    Assert.Equal(nearVenue.Longitude, withinRadiusEvent.Longitude);

    var wideRadius = Build([nearVenue, farVenue], gigs, [artist], radiusKm: 50);
    var expectedVenueIds = new[] { nearVenue.Id.Value, farVenue.Id.Value };
    var expectedDistances = new[] { 0.1, 30.0 };
    Assert.Equal(expectedVenueIds, wideRadius.Select(radarEvent => radarEvent.VenueId));
    Assert.Equal(expectedDistances, wideRadius.Select(radarEvent => radarEvent.DistanceKm));
  }

  [Fact]
  public void Window_includes_gigs_that_start_tonight()
  {
    var artist = CreateArtist("Late Artist", IndieGenre);
    var venue = CreateVenue("Late Bar", LatitudeOffset(0.1));
    var beforeWindow = CreateGig(venue, Tonight, new TimeOnly(17, 59), new TimeOnly(19, 0), artist);
    var atWindowStart = CreateGig(venue, Tonight, new TimeOnly(18, 0), new TimeOnly(19, 0), artist);
    var tonightGig = CreateGig(venue, Tonight, new TimeOnly(23, 30), new TimeOnly(2, 0), artist);
    var afterMidnight = CreateGig(venue, Tomorrow, new TimeOnly(3, 30), new TimeOnly(5, 0), artist);
    var atWindowEnd = CreateGig(venue, Tomorrow, new TimeOnly(4, 0), new TimeOnly(6, 0), artist);

    var events = Build(
      [venue],
      [beforeWindow, atWindowStart, tonightGig, afterMidnight, atWindowEnd],
      [artist]);

    var expectedIds = new[] { atWindowStart.Id.Value, tonightGig.Id.Value, afterMidnight.Id.Value };
    var expectedStartsAt = new[]
    {
      new DateTime(2026, 3, 14, 18, 0, 0),
      new DateTime(2026, 3, 14, 23, 30, 0),
      new DateTime(2026, 3, 15, 3, 30, 0),
    };
    Assert.Equal(expectedIds, events.Select(radarEvent => radarEvent.Id));
    Assert.Equal(expectedStartsAt, events.Select(radarEvent => radarEvent.StartsAt));
  }

  [Fact]
  public void Genre_filter_matches_any_artist_in_the_lineup()
  {
    var first = Artist.Create(
      "First Artist",
      isBand: false,
      genreIds: [IndieGenre, JazzGenre],
      bio: null,
      imageUrl: "https://cdn.cozy.test/first.jpg");
    var second = Artist.Create(
      "Second Artist",
      isBand: false,
      genreIds: [TechnoGenre, JazzGenre],
      bio: null,
      imageUrl: "https://cdn.cozy.test/second.jpg");
    var venue = CreateVenue("Genre Bar", LatitudeOffset(0.1));
    var gig = CreateGig(venue, Tonight, ShowStart, ShowEnd, first, second);

    var matching = Build([venue], [gig], [first, second], genreIds: [TechnoGenre]);
    var radarEvent = Assert.Single(matching);
    Assert.Equal(first.Id.Value, radarEvent.ArtistId);
    Assert.Equal("First Artist", radarEvent.ArtistName);
    Assert.Equal("https://cdn.cozy.test/first.jpg", radarEvent.ArtistImageUrl);

    var expectedGenres = new[] { IndieGenre, TechnoGenre, JazzGenre };
    Assert.Equal(expectedGenres, radarEvent.GenreIds);

    var noMatch = Build([venue], [gig], [first, second], genreIds: [AmbientGenre]);
    Assert.Empty(noMatch);

    var partialMatch = Build([venue], [gig], [first, second], genreIds: [TechnoGenre, AmbientGenre]);
    Assert.Single(partialMatch);
  }

  [Fact]
  public void Price_from_is_the_cheapest_ticket_or_null()
  {
    var artist = CreateArtist("Ticket Artist", IndieGenre);
    var venue = CreateVenue("Ticket Bar", LatitudeOffset(0.1));
    var paidGig = CreateGig(venue, Tonight, new TimeOnly(21, 0), new TimeOnly(23, 0), artist);
    var freeGig = CreateGig(venue, Tonight, new TimeOnly(22, 0), new TimeOnly(23, 30), artist);
    var tickets = new[]
    {
      CreateTicket(paidGig, "Early bird", 350m),
      CreateTicket(paidGig, "Standing", 450m),
    };

    var events = Build([venue], [paidGig, freeGig], [artist], tickets);

    Assert.Equal(paidGig.Id.Value, events[0].Id);
    Assert.Equal<decimal?>(350m, events[0].PriceFrom);
    Assert.Equal("THB", events[0].Currency);
    Assert.Equal(freeGig.Id.Value, events[1].Id);
    Assert.Null(events[1].PriceFrom);
  }

  [Fact]
  public void Results_are_ordered_by_distance_and_limited_by_take()
  {
    var artist = CreateArtist("Order Artist", IndieGenre);
    var nearVenue = CreateVenue("Near Bar", LatitudeOffset(0.1));
    var middleVenue = CreateVenue("Middle Bar", LatitudeOffset(0.5));
    var farVenue = CreateVenue("Far Bar", LatitudeOffset(0.9));
    var gigs = new[]
    {
      CreateGig(farVenue, Tonight, ShowStart, ShowEnd, artist),
      CreateGig(nearVenue, Tonight, ShowStart, ShowEnd, artist),
      CreateGig(middleVenue, Tonight, ShowStart, ShowEnd, artist),
    };

    var ordered = Build([nearVenue, middleVenue, farVenue], gigs, [artist]);
    var expectedVenueIds = new[] { nearVenue.Id.Value, middleVenue.Id.Value, farVenue.Id.Value };
    var expectedDistances = new[] { 0.1, 0.5, 0.9 };
    Assert.Equal(expectedVenueIds, ordered.Select(radarEvent => radarEvent.VenueId));
    Assert.Equal(expectedDistances, ordered.Select(radarEvent => radarEvent.DistanceKm));

    var limited = Build([nearVenue, middleVenue, farVenue], gigs, [artist], take: 2);
    var limitedVenueIds = new[] { nearVenue.Id.Value, middleVenue.Id.Value };
    Assert.Equal(limitedVenueIds, limited.Select(radarEvent => radarEvent.VenueId));

    // Rule 8's remaining tie-breakers: equal rounded distance -> StartsAt, then Id ascending.
    var firstAtVenue = CreateGig(nearVenue, Tonight, ShowStart, ShowEnd, artist);
    var secondAtVenue = CreateGig(nearVenue, Tonight, ShowStart, ShowEnd, artist);
    var tied = Build([nearVenue], [firstAtVenue, secondAtVenue], [artist]);
    var expectedTiedIds = new[] { firstAtVenue.Id.Value, secondAtVenue.Id.Value }.Order().ToArray();
    Assert.Equal(expectedTiedIds, tied.Select(radarEvent => radarEvent.Id));
  }

  private static double LatitudeOffset(double kilometers) => kilometers / KilometersPerDegreeOfLatitude;

  private static Venue CreateVenue(string name, double latitudeOffset) =>
    Venue.Create(
      name,
      "1 Sukhumvit Road, Bangkok",
      CenterLatitude + latitudeOffset,
      CenterLongitude,
      Guid.NewGuid(),
      [IndieGenre],
      area: "ทองหล่อ");

  private static Artist CreateArtist(string name, params Guid[] genreIds) =>
    Artist.Create(name, isBand: false, genreIds: genreIds, bio: null, imageUrl: null);

  private static Gig CreateGig(
    Venue venue,
    DateOnly date,
    TimeOnly startsAt,
    TimeOnly endsAt,
    params Artist[] lineup) =>
    Gig.Schedule(
      venue.Id.Value,
      date,
      startsAt,
      endsAt,
      $"{venue.Name} live",
      lineup.Select(artist => artist.Id.Value));

  private static TicketType CreateTicket(Gig gig, string name, decimal price) =>
    TicketType.Create(gig.Id.Value, name, price, capacity: 100);

  private static IReadOnlyList<RadarEvent> Build(
    IReadOnlyCollection<Venue> venues,
    IReadOnlyCollection<Gig> gigs,
    IReadOnlyCollection<Artist> artists,
    IReadOnlyCollection<TicketType>? ticketTypes = null,
    IReadOnlyCollection<Guid>? genreIds = null,
    double radiusKm = 5,
    int take = 30) =>
    RadarEventFactory.Build(
      venues,
      gigs,
      artists,
      ticketTypes ?? [],
      CenterLatitude,
      CenterLongitude,
      radiusKm,
      genreIds,
      WindowStart,
      WindowEnd,
      take);
}
