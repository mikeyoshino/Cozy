namespace Cozy.Server.UnitTests.Features.Radar;

using Cozy.Application.Features.Radar.SearchRadar;
using Cozy.Contracts.Features.Promotions;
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
  private static readonly DateTimeOffset Now = new(2026, 3, 14, 10, 0, 0, TimeSpan.Zero);
  private static readonly TimeOnly ShowStart = new(21, 0);
  private static readonly TimeOnly ShowEnd = new(23, 0);

  [Fact]
  public void Daytime_artist_is_featured_with_its_own_portrait_outside_the_event_page()
  {
    var near = CreateVenue("Near", 0);
    var daytime = CreateVenue("Matinee", LatitudeOffset(0.2));
    var portrait = "/media/artists/venue/portrait.jpg";
    var artist = Artist.Create("Singer", false, [JazzGenre], null, portrait);
    var other = CreateArtist("Later artist", JazzGenre);
    var afternoon = CreateGig(daytime, Tonight, new TimeOnly(16, 30), new TimeOnly(17, 30), artist);
    afternoon.SetDetails(daytime.Id.Value, "Main", "Matinee", "/poster.jpg", null, null, []);
    var evening = CreateGig(near, Tonight, ShowStart, ShowEnd, other);
    var later = CreateGig(daytime, Tonight, ShowStart, ShowEnd, other);
    var response = Search([near, daytime], [later, evening, afternoon], [artist, other], [], [],
      new SearchRadarQuery(CenterLatitude, CenterLongitude, 1, [JazzGenre], Take: 1));

    Assert.Equal(evening.Id.Value, Assert.Single(response.Events).Id);
    var pin = Assert.Single(response.NearbyVenues!, v => v.VenueId == daytime.Id.Value);
    Assert.Equal(artist.Id.Value, pin.FeaturedArtist?.ArtistId);
    Assert.Equal(portrait, pin.FeaturedArtist?.ArtistImageUrl);
    Assert.Equal(Now.AddMinutes(30), response.NextArtistChangeAtUtc);
  }

  [Fact]
  public void Overnight_set_gives_way_to_the_next_matching_set_on_the_local_calendar_date()
  {
    var venue = CreateVenue("Room", 0);
    var singer = CreateArtist("Singer", JazzGenre);
    var matinee = CreateArtist("Matinee", JazzGenre);
    var overnight = CreateGig(venue, Tonight, new TimeOnly(23, 0), new TimeOnly(2, 0), singer);
    var next = CreateGig(venue, Tomorrow, new TimeOnly(13, 0), new TimeOnly(14, 0), matinee);
    var other = CreateGig(venue, Tomorrow, new TimeOnly(9, 0), new TimeOnly(10, 0), singer);
    other.SetDetails(venue.Id.Value, "Side", null, null, null, null, [TechnoGenre]);
    var afterMidnightUtc = new DateTimeOffset(2026, 3, 14, 17, 30, 0, TimeSpan.Zero);
    var query = new SearchRadarQuery(CenterLatitude, CenterLongitude, 1, [JazzGenre]);
    SearchRadarResponse At(DateTimeOffset instant) => Search([venue], [other, next, overnight], [singer, matinee],
      [], [], query, instant);

    var live = At(afterMidnightUtc);
    Assert.Equal(singer.Id.Value, Assert.Single(live.NearbyVenues!).FeaturedArtist?.ArtistId);
    Assert.Equal(overnight.EndsAtUtc, live.NextArtistChangeAtUtc);
    var upcoming = At(overnight.EndsAtUtc);
    Assert.Equal(matinee.Id.Value, Assert.Single(upcoming.NearbyVenues!).FeaturedArtist?.ArtistId);
    Assert.Equal(next.StartsAtUtc, upcoming.NextArtistChangeAtUtc);
    Assert.Empty(At(next.EndsAtUtc).NearbyVenues!);
    var beforeMidnight = Search([venue], [next], [matinee], [], [], query with { GenreIds = null },
      afterMidnightUtc.AddHours(-1));
    Assert.Null(Assert.Single(beforeMidnight.NearbyVenues!).FeaturedArtist);
    Assert.Equal(afterMidnightUtc.AddMinutes(-30), beforeMidnight.NextArtistChangeAtUtc);
  }

  [Fact]
  public void Cancelled_performance_is_removed_from_radar()
  {
    var artist = CreateArtist("Headline", IndieGenre);
    var venue = CreateVenue("Main stage", 0);
    var gig = CreateGig(venue, Tonight, ShowStart, ShowEnd, artist);
    gig.Cancel();

    Assert.Empty(Build([venue], [gig], [artist]));
  }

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
  public void Radius_and_order_use_the_full_distance_before_display_rounding()
  {
    var artist = CreateArtist("Artist", IndieGenre);
    var near = CreateVenue("Near", LatitudeOffset(0.97));
    var farther = CreateVenue("Farther", LatitudeOffset(0.99));
    // The diagonal falls inside the latitude/longitude box and just outside the circle.
    var outside = Venue.Register("Outside", "bar", "Corner", CenterLatitude + LatitudeOffset(0.73),
      CenterLongitude + LatitudeOffset(0.73), Guid.NewGuid());
    var gigs = new[]
    {
      CreateGig(near, Tonight, new TimeOnly(23, 0), new TimeOnly(23, 30), artist),
      CreateGig(farther, Tonight, ShowStart, ShowEnd, artist),
      CreateGig(outside, Tonight, new TimeOnly(19, 0), ShowEnd, artist)
    };

    var query = new SearchRadarQuery(CenterLatitude, CenterLongitude, 1, null);
    var result = Search([outside, farther, near], gigs, [artist], [], [Offer(outside), Offer(farther), Offer(near)], query);

    var expectedIds = new[] { near.Id.Value, farther.Id.Value };
    Assert.Equal(expectedIds, result.Events.Select(e => e.VenueId));
    Assert.All(result.Events, e => Assert.Equal(1.0, e.DistanceKm));
    Assert.Equal(expectedIds, result.NearbyVenues!.Select(v => v.VenueId));
    Assert.Equal(expectedIds, result.Venues!.Select(v => v.VenueId));
    Assert.All(result.Venues!, v => Assert.Equal(1.0, v.DistanceKm));
  }

  [Fact]
  public void Nearby_includes_registered_venues_without_activity_and_uses_saved_coordinates()
  {
    var empty = Venue.Register("Registered", "bar", "1 Market St", CenterLatitude, CenterLongitude, Guid.NewGuid());
    var jazz = CreateArtist("Jazz artist", JazzGenre);
    var firstShow = CreateVenue("First Jazz Show", LatitudeOffset(0.1));
    var secondShow = CreateVenue("Second Jazz Show", LatitudeOffset(0.3));
    var venueGenre = Venue.Create("Jazz room", "2 Market St", CenterLatitude + LatitudeOffset(0.2), CenterLongitude,
      Guid.NewGuid(), [JazzGenre], area: "Old town");
    var closed = CreateVenue("Closed", 0);
    closed.Deactivate();
    var outside = CreateVenue("Outside", LatitudeOffset(1.02));
    Venue[] venues = [outside, secondShow, closed, venueGenre, empty, firstShow];
    Gig[] gigs = [CreateGig(firstShow, Tonight, ShowStart, ShowEnd, jazz), CreateGig(secondShow, Tonight, ShowStart, ShowEnd, jazz)];
    var query = new SearchRadarQuery(CenterLatitude, CenterLongitude, 1, null, Take: 1);
    var offers = new[] { Offer(secondShow), Offer(outside) };

    var response = Search(venues, gigs, [jazz], [], offers, query);
    var nearby = Assert.IsAssignableFrom<IReadOnlyList<RadarVenue>>(response.NearbyVenues);
    Assert.Equal(new[] { empty.Id.Value, firstShow.Id.Value, venueGenre.Id.Value, secondShow.Id.Value }, nearby.Select(v => v.VenueId));
    Assert.Equal(("Registered", "1 Market St", empty.Latitude, empty.Longitude),
      (nearby[0].VenueName, nearby[0].AddressLine, nearby[0].Latitude, nearby[0].Longitude));
    Assert.Equal("Old town", nearby[2].VenueArea);
    Assert.Equal(firstShow.Id.Value, Assert.Single(response.Events).VenueId);
    Assert.Equal(secondShow.Id.Value, Assert.Single(response.Venues!).VenueId);

    var filtered = Search(venues, gigs, [jazz], [], offers, query with { GenreIds = [JazzGenre] });
    Assert.Equal(new[] { firstShow.Id.Value, venueGenre.Id.Value, secondShow.Id.Value }, filtered.NearbyVenues!.Select(v => v.VenueId));
    var noGenreMatch = Search(venues, gigs, [jazz], [], offers, query with { GenreIds = [AmbientGenre] });
    Assert.Empty(noGenreMatch.NearbyVenues!);
    Assert.Empty(noGenreMatch.Events);
    Assert.Equal(secondShow.Id.Value, Assert.Single(noGenreMatch.Venues!).VenueId);
  }

  [Theory]
  [InlineData(0, 179.999, 0, -179.999)]
  [InlineData(89.999, 0, 89.999, 180)]
  [InlineData(-89.999, 0, -89.999, 180)]
  public void Radius_wraps_across_the_date_line_and_poles(double latitude, double longitude, double venueLatitude, double venueLongitude)
  {
    var venue = Venue.Register("Across", "bar", "3 Market St", venueLatitude, venueLongitude, Guid.NewGuid());
    var response = Search([venue], [], [], [], [], new SearchRadarQuery(latitude, longitude, 0.5, null));

    var nearby = Assert.Single(response.NearbyVenues!);
    Assert.Equal(venue.Id.Value, nearby.VenueId);
    Assert.InRange(nearby.DistanceKm, 0.22, 0.23);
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

    // Equal distances use start time, then event ID.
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

  private static PublicOffer Offer(Venue venue) =>
    new(Guid.NewGuid(), venue.Id.Value, "Special", "", OfferKind.Benefit, 0, "", "", Now.AddHours(2),
      Now, Now.AddHours(2), null, 1, true, []);

  private static IReadOnlyList<RadarEvent> Build(
    IReadOnlyCollection<Venue> venues,
    IReadOnlyCollection<Gig> gigs,
    IReadOnlyCollection<Artist> artists,
    IReadOnlyCollection<TicketType>? ticketTypes = null,
    IReadOnlyCollection<Guid>? genreIds = null,
    double radiusKm = 5,
    int take = 30) =>
    Search(venues, gigs, artists, ticketTypes ?? [], [], new SearchRadarQuery(CenterLatitude, CenterLongitude, radiusKm, genreIds?.ToList(), take)).Events;

  private static SearchRadarResponse Search(IReadOnlyCollection<Venue> venues, IReadOnlyCollection<Gig> gigs,
    IReadOnlyCollection<Artist> artists, IReadOnlyCollection<TicketType> tickets, IReadOnlyCollection<PublicOffer> offers,
    SearchRadarQuery query, DateTimeOffset? now = null)
  {
    var matches = RadarVenueSearch.WithinRadius(venues.AsQueryable(), query).ToList();
    var events = RadarEventFactory.Build(matches, gigs, artists, tickets, query.GenreIds, now ?? Now);
    return RadarVenueSearch.Results(matches, events, offers, query);
  }
}
