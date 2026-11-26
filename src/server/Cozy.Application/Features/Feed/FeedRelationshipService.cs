namespace Cozy.Application.Features.Feed;

using Cozy.Contracts.Features.Feed.V2;
using Cozy.Domain.Features.Media;
using System.Text.Json;

public sealed partial class FeedService
{
  private async Task Set(Guid target, string kind, bool desired, CancellationToken ct)
  {
    var actor = Actor;
    var existing = await Query<FeedRelationship>().SingleOrDefaultAsync(x => x.ActorId == actor && x.TargetId == target && x.Kind == kind, ct);
    if (desired && existing == null)
    {
      Repo<FeedRelationship>().Add(new()
      {
        ActorId = actor,
        TargetId = target,
        Kind = kind
      });
    }
    else if (!desired && existing != null)
    {
      Repo<FeedRelationship>().Remove(existing);
    }
  }

  public Task<ReactionState> React(Guid id, bool desired, bool comment, CancellationToken ct) => Write(async () =>
  {
    var kind = comment ? "comment-like" : "like";
    Guid recipient;
    Guid postId;
    var historicalLikes = 0;
    if (comment)
    {
      var target = await Comment(id, ct);
      await PostAsync(target.PostId, ct);
      recipient = target.AuthorId;
      postId = target.PostId;
    }
    else
    {
      var target = await PostAsync(id, ct);
      historicalLikes = target.LikeCount;
      recipient = target.AuthorUserId;
      postId = id;
    }
    var source = $"{kind}:{id}:{Actor}";
    if (desired && !Has(id, kind) && !await Query<FeedNotification>().AnyAsync(x => x.SourceEventId == source, ct))
    {
      Notify(recipient, "heart", postId, comment ? id : null, source);
    }
    await Set(id, kind, desired, ct);
    await db.SaveChangesAsync(ct);
    return new ReactionState(historicalLikes + await Query<FeedRelationship>().CountAsync(x => x.TargetId == id && x.Kind == (comment ? "comment-like" : "like"), ct), desired);

  }, ct);

  public Task<bool> Personal(Guid id, string kind, bool desired, CancellationToken ct) => Write(async () =>
  {
    if (Has(id, kind) != desired)
    {
      await PostAsync(id, ct);
      await Set(id, kind, desired, ct);
    }
    return true;
  }, ct);

  public Task<RelationshipState> Relationship(Guid id, string kind, bool desired, CancellationToken ct) => Write(async () =>
  {
    if (id == Actor)
    {
      throw new FeedException("Self relationships are not allowed.");
    }
    await Profile(id, ct);
    await Set(id, kind, desired, ct);
    await db.SaveChangesAsync(ct);
    return new RelationshipState(Has(id, "follow"), await Query<FeedRelationship>().CountAsync(x => x.TargetId == id && x.Kind == "follow", ct));
  }, ct);

  public async Task<CursorPage<PublicProfile>> Likes(Guid id, string? cursor, int limit, CancellationToken ct)
  {
    await PostAsync(id, ct);
    var likes = Query<FeedRelationship>().Where(x => x.TargetId == id && x.Kind == "like");
    var page = await QueryPage(likes, x => x.CreatedAt, x => x.ActorId, x => x.ActorId,
      key => key, "likes:" + id, cursor, limit, ct);
    var profiles = new List<PublicProfile>();
    foreach (var l in page.Items)
    {
      profiles.Add(await Profile(l.ActorId, ct));
    }
    return new(profiles, page.NextCursor, page.HasMore);
  }

}
