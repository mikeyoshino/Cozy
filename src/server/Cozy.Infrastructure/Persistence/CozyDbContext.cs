namespace Cozy.Infrastructure.Persistence;

using Cozy.Application.Abstractions;
using Cozy.Domain.Features.Chat;
using Cozy.Domain.Features.Profiles;
using Cozy.Infrastructure.Persistence.Repositories;

/// <summary>
/// One context for the whole product (module privacy is a namespace rule, not an assembly rule —
/// see docs/00-architecture-overview.md). Entity mapping lives next to each aggregate in its slice.
/// </summary>
public sealed class CozyDbContext(DbContextOptions<CozyDbContext> options) : DbContext(options), IUnitOfWork
{
  public DbSet<User> Users => Set<User>();

  public DbSet<OtpChallenge> OtpChallenges => Set<OtpChallenge>();

  public DbSet<Genre> Genres => Set<Genre>();

  public DbSet<UserProfile> UserProfiles => Set<UserProfile>();

  public DbSet<UserGenre> UserGenres => Set<UserGenre>();

  public DbSet<PublicProfilePhoto> PublicProfilePhotos => Set<PublicProfilePhoto>();

  public DbSet<UserBlock> UserBlocks => Set<UserBlock>();
  public DbSet<Conversation> Conversations => Set<Conversation>();
  public DbSet<ConversationMember> ConversationMembers => Set<ConversationMember>();
  public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
  public DbSet<ChatAttachment> ChatAttachments => Set<ChatAttachment>();
  public DbSet<ChatOutbox> ChatOutbox => Set<ChatOutbox>();
  public DbSet<SocialWriteQuota> SocialWriteQuotas => Set<SocialWriteQuota>();
  public DbSet<ConversationReceiptLease> ConversationReceiptLeases => Set<ConversationReceiptLease>();
  public DbSet<Cozy.Domain.Features.Parties.Party> Parties => Set<Cozy.Domain.Features.Parties.Party>();
  public DbSet<Cozy.Domain.Features.Parties.PartyMember> PartyMembers => Set<Cozy.Domain.Features.Parties.PartyMember>();

  public DbSet<Venue> Venues => Set<Venue>();

  public DbSet<Artist> Artists => Set<Artist>();

  public DbSet<Gig> Gigs => Set<Gig>();

  public DbSet<Post> Posts => Set<Post>();

  public DbSet<TicketType> TicketTypes => Set<TicketType>();

  public DbSet<TicketOrder> TicketOrders => Set<TicketOrder>();

  public DbSet<Ticket> Tickets => Set<Ticket>();

  public DbSet<Listing> Listings => Set<Listing>();

  public IRepository<TEntity> Repository<TEntity>() where TEntity : class => new EfRepository<TEntity>(this);

  public Task<TResult> ExecuteInTransactionAsync<TResult>(
    Func<Task<TResult>> operation,
    CancellationToken cancellationToken,
    Func<TResult, bool>? shouldCommit = null)
  {
    if (ChangeTracker.HasChanges())
    {
      throw new InvalidOperationException("Save pending changes first, or stage them inside the transaction callback.");
    }

    return Database.CreateExecutionStrategy().ExecuteAsync(async ct =>
    {
      // Each retry must reload the rows protected by its new transaction and locks.
      ChangeTracker.Clear();
      await using var transaction = await Database.BeginTransactionAsync(ct);
      try
      {
        var result = await operation();
        if (shouldCommit is null || shouldCommit(result))
        {
          await transaction.CommitAsync(ct);
        }
        else
        {
          ChangeTracker.Clear();
        }

        return result;
      }
      catch
      {
        ChangeTracker.Clear();
        throw;
      }
    }, cancellationToken);
  }

  protected override void OnModelCreating(ModelBuilder modelBuilder)
  {
    base.OnModelCreating(modelBuilder);
    modelBuilder.ApplyConfigurationsFromAssembly(typeof(CozyDbContext).Assembly);
    modelBuilder.ApplySnakeCaseNames();
  }
}
