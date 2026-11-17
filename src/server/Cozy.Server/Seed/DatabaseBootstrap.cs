namespace Cozy.Platform.Seed;

using Cozy.Features.Artists;
using Cozy.Features.Feed;
using Cozy.Features.Gigs;
using Cozy.Features.Identity;
using Cozy.Features.Ticketing;
using Cozy.Features.Venues;
using Cozy.Platform.Persistence;
using Microsoft.EntityFrameworkCore;

/// <summary>
/// Development bootstrap: create the schema and a small demo graph so the mobile apps have
/// something to render before auth/SMS is wired.
/// </summary>
public static class DatabaseBootstrap
{
  public static async Task EnsureDatabaseAndSeedAsync(this WebApplication app)
  {
    using var scope = app.Services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<CozyDbContext>();

    await dbContext.Database.EnsureCreatedAsync();

    if (await dbContext.Venues.AnyAsync())
    {
      return;
    }

    var genres = new Dictionary<string, Guid>
    {
      ["rock"] = Guid.NewGuid(),
      ["hiphop"] = Guid.NewGuid(),
      ["edm"] = Guid.NewGuid(),
      ["indie"] = Guid.NewGuid()
    };

    var owner = User.Register("+66890000001", "Prow Ratchada", UserRole.Store);
    owner.Verify();

    var venue = Venue.Create(
      "Prow Ratchada",
      "Soi Ratchadaphisek 7, Bangkok",
      13.7699,
      100.5730,
      owner.Id.Value,
      [genres["rock"], genres["indie"]]);

    var artist = Artist.Create("The Midnight Owls", isBand: true, [genres["rock"], genres["indie"]], "Bangkok based indie rock band.");
    var secondArtist = Artist.Create("DJ Nok", isBand: false, [genres["edm"]], "Resident DJ at Prow.");

    var today = DateOnly.FromDateTime(DateTime.UtcNow);
    var gig = Gig.Schedule(venue.Id.Value, today.AddDays(2), new TimeOnly(21, 0), new TimeOnly(23, 30), "Indie Night", [artist.Id.Value]);
    var secondGig = Gig.Schedule(venue.Id.Value, today.AddDays(4), new TimeOnly(22, 0), new TimeOnly(1, 0), "Late EDM", [secondArtist.Id.Value]);

    var post = Post.Publish(owner.Id.Value, "Indie Night this Friday — 3 bands, 1 stage.", venue.Id.Value);

    var generalAdmission = TicketType.Create(gig.Id.Value, "General Admission", 450m, 200);
    var earlyBird = TicketType.Create(gig.Id.Value, "Early Bird", 350m, 50);

    dbContext.Users.Add(owner);
    dbContext.Venues.Add(venue);
    dbContext.Artists.AddRange(artist, secondArtist);
    dbContext.Gigs.AddRange(gig, secondGig);
    dbContext.Posts.Add(post);
    dbContext.TicketTypes.AddRange(generalAdmission, earlyBird);

    await dbContext.SaveChangesAsync();
  }
}
