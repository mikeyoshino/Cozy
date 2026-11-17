namespace Cozy.Application.Abstractions;

using Cozy.Domain.Artists;
using Cozy.Domain.Feed;
using Cozy.Domain.Gigs;
using Cozy.Domain.Identity;
using Cozy.Domain.Marketplace;
using Cozy.Domain.Ticketing;
using Cozy.Domain.Venues;
using Microsoft.EntityFrameworkCore;

/// <summary>
/// The database surface handlers work against. One abstraction instead of a repository per
/// aggregate: a repository is only worth adding when the query is non-trivial
/// (see <see cref="IVenueRepository"/> for that example).
/// </summary>
public interface IAppDbContext
{
  DbSet<User> Users { get; }

  DbSet<Venue> Venues { get; }

  DbSet<Artist> Artists { get; }

  DbSet<Gig> Gigs { get; }

  DbSet<Post> Posts { get; }

  DbSet<TicketType> TicketTypes { get; }

  DbSet<TicketOrder> TicketOrders { get; }

  DbSet<Ticket> Tickets { get; }

  DbSet<Listing> Listings { get; }

  Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
