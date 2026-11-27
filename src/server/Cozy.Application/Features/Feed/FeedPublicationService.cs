namespace Cozy.Application.Features.Feed;

using Cozy.Contracts.Features.Feed.V2;
using Cozy.Application.Common.Diagnostics;
using Cozy.Domain.Features.Media;
using System.Text.Json;

public sealed partial class FeedService
{
  private async Task Mentions(string text, MentionInput[] mentions, Guid? postId, Guid? commentId, CancellationToken ct, Guid? notificationPostId = null)
  {
    var end = -1;
    var notified = new HashSet<Guid>();
    foreach (var mention in mentions.OrderBy(x => x.Start))
    {
      var profile = await Profile(mention.UserId, ct);
      if (mention.Start < 0 || mention.Length <= 1 || mention.Start < end || mention.Start > text.Length || mention.Length > text.Length - mention.Start || text.Substring(mention.Start, mention.Length) != "@" + profile.Handle)
      {
        throw new FeedException("Invalid mention span or handle.");
      }
      end = mention.Start + mention.Length;
      Repo<FeedMention>().Add(new()
      {
        PostId = postId,
        CommentId = commentId,
        UserId = mention.UserId,
        Start = mention.Start,
        Length = mention.Length
      });
      if (notified.Add(mention.UserId))
      {
        Notify(mention.UserId, "mention", notificationPostId ?? postId, commentId, (commentId ?? postId)!.Value.ToString());
      }
    }
  }

  private void Notify(Guid recipient, string kind, Guid? post, Guid? comment, string source)
  {
    if (recipient != Actor)
    {
      Repo<FeedNotification>().Add(new()
      {
        RecipientId = recipient,
        ActorId = Actor,
        Kind = kind,
        PostId = post,
        CommentId = comment,
        SourceEventId = source
      });
    }
  }

  public Task<PostState> Create(CreateFeedPost request, string? key, CancellationToken ct) => Once("post", key, request, async () =>
  {
    if (request.Text == null || request.MediaIds == null || request.Mentions == null || request.MediaIds.Length > 4 || request.MediaIds.Distinct().Count() != request.MediaIds.Length)
    {
      throw new FeedException("Invalid post or media selection.");
    }

    if (request.VenueId is { } venue && !await Query<Venue>().AnyAsync(x => x.Id == new VenueId(venue) && x.IsActive, ct))
    {
      throw new FeedException("Venue unavailable.");
    }

    foreach (var mediaId in request.MediaIds.Order())
    {
      await locks.LockAsync("media:" + mediaId, ct);
    }
    var assets = await Query<MediaAsset>().Where(x => request.MediaIds.Contains(x.Id)).ToListAsync(ct);
    if (assets.Count != request.MediaIds.Length || assets.Any(x => x.OwnerId != Actor || x.PostId != null))
    {
      throw new FeedException("Media unavailable.");
    }

    var post = Post.RequestPublication(Actor, request.Text, request.VenueId, assets.Count > 0, assets.All(x => x.Status == MediaStatus.Ready), DateTimeOffset.UtcNow);
    Repo<Post>().Add(post);

    foreach (var asset in assets)
    {
      asset.Attach(Actor, post.Id.Value, DateTimeOffset.UtcNow);
      Repo<PostMedia>().Add(new()
      {
        PostId = post.Id.Value,
        MediaId = asset.Id,
        SortOrder = Array.IndexOf(request.MediaIds, asset.Id)
      });
    }

    await Mentions(request.Text, request.Mentions, post.Id.Value, null, ct);
    return new PostState(post.Id.Value, post.Status.ToString(), post.Version, [], false);

  }, ct);

  public async Task<PostState> Status(Guid id, CancellationToken ct)
  {
    var p = await PostAsync(id, ct, true);
    var failed = await Query<MediaAsset>().Where(x => x.PostId == id && x.Status == MediaStatus.Failed).Select(x => x.Id).ToArrayAsync(ct);
    return new(id, p.Status.ToString(), p.Version, failed, p.Status == PostStatus.Failed && failed.Length > 0 && !await Query<MediaAsset>().AnyAsync(x => x.PostId == id && x.Status == MediaStatus.Failed && x.ErrorCode != "media_processing_unavailable", ct));
  }

  public Task<bool> Delete(Guid id, long version, CancellationToken ct) => Write(async () =>
  {
    await locks.LockAsync("post:" + id, ct);
    var p = await PostAsync(id, ct, true);
    CheckVersion(p.Version, version);
    var mediaIds = await Query<MediaAsset>().Where(x => x.PostId == id).Select(x => x.Id).ToListAsync(ct);
    foreach (var mediaId in mediaIds.Order())
    {
      await locks.LockAsync("media:" + mediaId, ct);
      var asset = await Repo<MediaAsset>().FindAsync(x => x.Id == mediaId, ct);
      asset!.Delete();
    }
    p.Delete(Actor);
    return true;
  }, ct);

  private static void CheckVersion(long actual, long expected)
  {
    if (actual != expected)
    {
      throw new FeedException("Version conflict.", 409);
    }
  }

  public Task<PostState> Retry(Guid id, long version, CancellationToken ct) => Write(async () =>
  {
    await locks.LockAsync("post:" + id, ct);
    var post = await PostAsync(id, ct, true);
    CheckVersion(post.Version, version);
    if (post.Status != PostStatus.Failed)
    {
      throw new FeedException("Only failed posts can be retried.", 409);
    }
    var mediaIds = await Query<MediaAsset>().Where(x => x.PostId == id).Select(x => x.Id).ToListAsync(ct);
    foreach (var mediaId in mediaIds.Order())
    {
      await locks.LockAsync("media:" + mediaId, ct);
    }
    var assets = await Query<MediaAsset>().Where(x => x.PostId == id).ToListAsync(ct);
    foreach (var asset in assets.Where(x => x.Status == MediaStatus.Failed))
    {
      await locks.LockAsync("media:" + asset.Id, ct);
      asset.Retry(asset.Version);
      Repo<MediaOutboxMessage>().Add(MediaTraceContext.CreateOutbox(asset.Id, "ImageProcessingRequested"));
    }
    post.RetryPublication();
    return new PostState(id, post.Status.ToString(), post.Version, [], false);
  }, ct);

}
