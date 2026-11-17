namespace Cozy.Platform.Persistence;

using Cozy.Features.Artists;
using Cozy.Features.Feed;
using Cozy.Features.Gigs;
using Cozy.Features.Identity;
using Cozy.Features.Marketplace;
using Cozy.Features.Ticketing;
using Cozy.Features.Venues;

/// <summary>
/// One context for the whole product (module privacy is a namespace rule, not an assembly rule —
/// see docs/00-architecture-overview.md). Entity mapping lives next to each aggregate in its slice.
/// </summary>
public sealed class CozyDbContext(DbContextOptions<CozyDbContext> options) : DbContext(options), IUnitOfWork
{
  public DbSet<User> Users => Set<User>();

  public DbSet<Venue> Venues => Set<Venue>();

  public DbSet<Artist> Artists => Set<Artist>();

  public DbSet<Gig> Gigs => Set<Gig>();

  public DbSet<Post> Posts => Set<Post>();

  public DbSet<TicketType> TicketTypes => Set<TicketType>();

  public DbSet<TicketOrder> TicketOrders => Set<TicketOrder>();

  public DbSet<Ticket> Tickets => Set<Ticket>();

  public DbSet<Listing> Listings => Set<Listing>();

  protected override void OnModelCreating(ModelBuilder modelBuilder)
  {
    base.OnModelCreating(modelBuilder);
    modelBuilder.ApplyConfigurationsFromAssembly(typeof(CozyDbContext).Assembly);
    modelBuilder.ApplySnakeCaseNames();
  }

  Task IUnitOfWork.SaveChangesAsync(CancellationToken cancellationToken) => SaveChangesAsync(cancellationToken);
}
