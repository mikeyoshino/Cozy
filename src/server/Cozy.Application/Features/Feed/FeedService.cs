namespace Cozy.Application.Features.Feed;

using Cozy.Contracts.Features.Feed.V2;
using Cozy.Domain.Features.Media;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

public sealed partial class FeedService(IUnitOfWork db, ICurrentUser user, IFeedTransactionLocks locks, IFeedCursorProtector cursors, IFeedPostPaging paging)
{
  private IRepository<T> Repo<T>() where T : class => db.Repository<T>();

  private IQueryable<T> Query<T>() where T : class => Repo<T>().Query();

  private Guid Actor => user.IsAuthenticated ? user.UserId : throw new FeedException("Authentication required.", 401);

  private async Task<T> Write<T>(Func<Task<T>> action, CancellationToken ct) => await db.ExecuteInTransactionAsync(async () =>
  {
    await locks.LockAsync("feed-social", ct);
    var result = await action();
    await db.SaveChangesAsync(ct);
    return result;
  }, ct);

  private async Task<T> Once<T>(string operation, string? key, object payload, Func<Task<T>> action, CancellationToken ct)
  {
    if (string.IsNullOrWhiteSpace(key) || key.Length > 100)
    {
      throw new FeedException("A valid Idempotency-Key is required.");
    }

    var actor = Actor;

    var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload))));

    return await Write(async () =>
    {
      var existing = await Query<FeedIdempotency>().SingleOrDefaultAsync(x => x.ActorId == actor && x.Operation == operation && x.Key == key, ct);

      if (existing != null)
      {
        if (existing.RequestHash != hash)
        {
          throw new FeedException("Idempotency key payload conflict.", 409);
        }
        return JsonSerializer.Deserialize<T>(existing.Result)!;
      }

      var result = await action();
      Repo<FeedIdempotency>().Add(new()
      {
        ActorId = actor,
        Operation = operation,
        Key = key,
        RequestHash = hash,
        Result = JsonSerializer.Serialize(result)
      });
      return result;

    }, ct);

  }

  private bool Has(Guid target, string kind) => Query<FeedRelationship>().Any(x => x.ActorId == user.UserId && x.TargetId == target && x.Kind == kind);

  private async Task<Post> PostAsync(Guid id, CancellationToken ct, bool owner = false, bool admin = false)
  {
    var post = await Repo<Post>().FindAsync(x => x.Id == new PostId(id), ct) ?? throw new FeedException("Post unavailable.", 404);

    if (admin)
    {
      await Admin(ct);
      return post;
    }

    if (owner)
    {
      if (post.AuthorUserId != Actor)
      {
        throw new FeedException("Only the author can perform this action.", 403);
      }
      return post;
    }

    if (post.Status != PostStatus.Published || post.Visibility == PostVisibility.Group || (post.Visibility == PostVisibility.Followers && post.AuthorUserId != user.UserId && !Has(post.AuthorUserId, "follow")) || Has(id, "hide") || Has(post.AuthorUserId, "mute"))
    {
      throw new FeedException("Post unavailable.", 404);
    }

    return post;

  }

  private async Task Admin(CancellationToken ct)
  {
    var actor = Actor;
    if (!await Query<User>().AnyAsync(x => x.Id == new UserId(actor) && x.Role == UserRole.Admin, ct))
    {
      throw new FeedException("Platform administrator permission required.", 403);
    }
  }

}
