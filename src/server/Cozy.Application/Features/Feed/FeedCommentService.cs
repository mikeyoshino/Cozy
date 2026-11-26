namespace Cozy.Application.Features.Feed;

using Cozy.Contracts.Features.Feed.V2;
using Cozy.Domain.Features.Media;
using System.Text.Json;

public sealed partial class FeedService
{
  private async Task<FeedComment> Comment(Guid id, CancellationToken ct) => await Repo<FeedComment>().FindAsync(x => x.Id == id && x.DeletedAt == null, ct) ?? throw new FeedException("Comment unavailable.", 404);

  private async Task<CommentDetails> CommentDto(FeedComment c, CancellationToken ct) => new(c.Id, c.PostId, c.RootId, await Profile(c.AuthorId, ct), c.Text, await Query<FeedMention>().Where(x => x.CommentId == c.Id).Select(x => new MentionInput(x.UserId, x.Start, x.Length)).ToListAsync(ct), c.CreatedAt, await Query<FeedRelationship>().CountAsync(x => x.TargetId == c.Id && x.Kind == "comment-like", ct), await Query<FeedComment>().CountAsync(x => x.RootId == c.Id && x.DeletedAt == null, ct), Has(c.Id, "comment-like"));

  public async Task<CursorPage<CommentDetails>> Comments(Guid id, bool replies, string? cursor, int limit, CancellationToken ct)
  {
    var postId = id;
    Guid? root = null;
    if (replies)
    {
      var comment = await Comment(id, ct);
      if (comment.RootId != null)
      {
        throw new FeedException("Replies must reference a root comment.");
      }
      postId = comment.PostId;
      root = id;
    }
    await PostAsync(postId, ct);
    var comments = Query<FeedComment>().Where(x => x.PostId == postId && x.RootId == root && x.DeletedAt == null);
    var page = await QueryPage(comments, x => x.CreatedAt, x => x.Id, x => x.Id,
      key => key, "comments:" + id + ":" + replies, cursor, limit, ct);
    var result = new List<CommentDetails>();
    foreach (var c in page.Items)
    {
      result.Add(await CommentDto(c, ct));
    }
    return new(result, page.NextCursor, page.HasMore);
  }

  public Task<CommentDetails> AddComment(Guid id, CreateFeedComment request, string? key, CancellationToken ct) => Once("comment:" + id, key, request, async () =>
  {
    var post = await PostAsync(id, ct);
    if (string.IsNullOrWhiteSpace(request.Text) || request.Text.Length > 280 || request.Mentions == null)
    {
      throw new FeedException("Comment must contain 1 to 280 characters.");
    }

    FeedComment? root = null;
    if (request.RootId is { } rootId)
    {
      root = await Comment(rootId, ct);
      if (root.PostId != id || root.RootId != null)
      {
        throw new FeedException("Reply root must belong to this post.");
      }
    }

    var comment = new FeedComment
    {
      PostId = id,
      AuthorId = Actor,
      RootId = request.RootId,
      Text = request.Text
    }
  ;
    Repo<FeedComment>().Add(comment);
    await Mentions(request.Text, request.Mentions, null, comment.Id, ct, id);
    Notify(root?.AuthorId ?? post.AuthorUserId, root == null ? "comment" : "reply", id, comment.Id, comment.Id.ToString());
    await db.SaveChangesAsync(ct);
    return await CommentDto(comment, ct);

  }, ct);

}
