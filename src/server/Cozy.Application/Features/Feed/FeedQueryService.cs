namespace Cozy.Application.Features.Feed;

using Cozy.Contracts.Features.Feed.V2;
using Cozy.Domain.Features.Media;
using System.Text.Json;
using System.Linq.Expressions;

public sealed partial class FeedService
{
  public async Task<PublicProfile> Profile(Guid id, CancellationToken ct)
  {
    var person = await Repo<User>().FindAsync(x => x.Id == new UserId(id), ct) ?? throw new FeedException("Profile unavailable.", 404);

    return PublicProfile.From(person.Id.Value, person.DisplayName, Has(id, "follow"), await Query<FeedRelationship>().CountAsync(x => x.TargetId == id && x.Kind == "follow", ct));

  }

  public Task<PublicProfile> Me(CancellationToken ct) => Profile(Actor, ct);

  private async Task<PostDetails> Details(Post p, CancellationToken ct)
  {
    var id = p.Id.Value;
    var venue = p.VenueId is { } vid ? await Repo<Venue>().FindAsync(x => x.Id == new VenueId(vid), ct) : null;

    var attachments = await Query<PostMedia>().Where(x => x.PostId == id).OrderBy(x => x.SortOrder).ToListAsync(ct);

    var media = new List<FeedMedia>();
    foreach (var a in attachments)
    {
      var variants = await Query<MediaVariant>().Where(x => x.MediaId == a.MediaId).ToListAsync(ct);
      media.Add(new(a.MediaId, a.SortOrder, variants.Select(x => FeedVariant.From(x.MediaId, x.Type, x.Version, x.Width, x.Height)).ToList()));
    }

    var projection = new PostProjection(id, p.Version, p.AuthorUserId, p.Text, p.PublishedAt, p.LikeCount, p.Status.ToString());
    var mentions = await Query<FeedMention>().Where(x => x.PostId == id)
      .Select(x => new MentionInput(x.UserId, x.Start, x.Length)).ToListAsync(ct);
    var venueSummary = venue is null ? null : new VenueSummary(venue.Id.Value, venue.Name, venue.Area, venue.Latitude, venue.Longitude);
    var reactionCount = await Query<FeedRelationship>().CountAsync(x => x.TargetId == id && x.Kind == "like", ct);
    var commentCount = await Query<FeedComment>().CountAsync(x => x.PostId == id && x.DeletedAt == null, ct);
    var likedBy = await Query<FeedRelationship>().Where(x => x.TargetId == id && x.Kind == "like")
      .OrderByDescending(x => x.CreatedAt).Take(3).Select(x => x.ActorId).ToListAsync(ct);
    var likePreview = new List<PublicProfile>();
    foreach (var likerId in likedBy)
    {
      likePreview.Add(await Profile(likerId, ct));
    }
    var firstComment = await Query<FeedComment>().Where(x => x.PostId == id && x.RootId == null && x.DeletedAt == null)
      .OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).FirstOrDefaultAsync(ct);
    return PostDetails.From(projection, await Profile(p.AuthorUserId, ct), mentions, venueSummary,
      media, reactionCount, commentCount, Has(id, "like"), Has(id, "save"), user.UserId) with
    {
      LikePreview = likePreview,
      CommentPreview = firstComment is null ? null : await CommentDto(firstComment, ct)
    };

  }

  public async Task<PostDetails> Get(Guid id, CancellationToken ct) => await Details(await PostAsync(id, ct), ct);

  private (DateTimeOffset Timestamp, Guid Id) DecodeCursor(string cursor, string context)
  {
    try
    {
      var parts = JsonSerializer.Deserialize<string[]>(cursors.Unprotect(cursor))!;
      if (parts.Length != 3 || parts[0] != context)
      {
        throw new FeedException("Invalid cursor for this query.");
      }
      return (DateTimeOffset.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture), Guid.Parse(parts[2]));
    }
    catch (Exception error) when (error is not FeedException)
    {
      throw new FeedException("Invalid cursor for this query.");
    }
  }

  private async Task<CursorPage<T>> QueryPage<T, TKey>(IQueryable<T> query,
    Expression<Func<T, DateTimeOffset>> timestamp, Expression<Func<T, TKey>> key,
    Func<T, Guid> id, Func<Guid, TKey> convertKey, string context, string? cursor, int limit, CancellationToken ct)
  {
    if (limit is < 1 or > 50)
    {
      throw new FeedException("Limit must be between 1 and 50.");
    }
    context = user.UserId + ":" + context;
    if (cursor != null)
    {
      var position = DecodeCursor(cursor, context);
      query = paging.Before(query, timestamp, key, position.Timestamp, convertKey(position.Id));
    }
    var rows = await query.OrderByDescending(timestamp).ThenByDescending(key).Take(limit + 1).ToListAsync(ct);
    return Page(rows, timestamp.Compile(), id, context, null, limit);
  }

  private CursorPage<T> Page<T>(IEnumerable<T> source, Func<T, DateTimeOffset> time, Func<T, Guid> id, string context, string? cursor, int limit)
  {
    if (limit is < 1 or > 50)
    {
      throw new FeedException("Limit must be between 1 and 50.");
    }

    var ordered = source.OrderByDescending(time).ThenByDescending(id);

    IEnumerable<T> rows = ordered;

    if (cursor != null)
    {
      try
      {
        var position = DecodeCursor(cursor, context);
        var stamp = position.Timestamp;
        var last = position.Id;
        rows = rows.Where(x => time(x) < stamp || (time(x) == stamp && id(x).CompareTo(last) < 0));
      }
      catch
      {
        throw new FeedException("Invalid cursor for this query.");
      }
    }

    var found = rows.Take(limit + 1).ToList();
    var more = found.Count > limit;
    var result = found.Take(limit).ToList();
    var tail = result.LastOrDefault();
    var next = more && tail != null ? cursors.Protect(JsonSerializer.Serialize(new[]{
context,time(tail).ToString("O"),id(tail).ToString()})) : null;

    return new(result, next, more);

  }

  public async Task<CursorPage<PostDetails>> Feed(FeedQuery request, CancellationToken ct, Guid? author = null, bool saved = false, bool admin = false)
  {
    if (admin)
    {
      await Admin(ct);
    }

    if (request.Mode is not ("all" or "following" or "nearby"))
    {
      throw new FeedException("Unknown feed mode.");
    }

    if (request.Mode == "nearby" && (request.Latitude is null || request.Longitude is null || !double.IsFinite(request.Latitude.Value) || !double.IsFinite(request.Longitude.Value) || Math.Abs(request.Latitude.Value) > 90 || Math.Abs(request.Longitude.Value) > 180 || (!double.IsFinite(request.RadiusKm) || request.RadiusKm is <= 0 or > 100)))
    {
      throw new FeedException("Valid coordinates and radius are required.");
    }

    if (request.Limit is < 1 or > 50)
    {
      throw new FeedException("Limit must be between 1 and 50.");
    }
    var relationships = await Query<FeedRelationship>().Where(x => x.ActorId == user.UserId).ToListAsync(ct);
    var followed = relationships.Where(x => x.Kind == "follow").Select(x => x.TargetId).ToArray();
    var hidden = relationships.Where(x => x.Kind == "hide").Select(x => new PostId(x.TargetId)).ToArray();
    var muted = relationships.Where(x => x.Kind == "mute").Select(x => x.TargetId).ToArray();
    var savedIds = relationships.Where(x => x.Kind == "save").Select(x => new PostId(x.TargetId)).ToArray();
    var posts = Query<Post>();
    if (!admin)
    {
      posts = posts.Where(x => x.Status == PostStatus.Published &&
        (x.Visibility == PostVisibility.Public ||
          (x.Visibility == PostVisibility.Followers && (x.AuthorUserId == user.UserId || followed.Contains(x.AuthorUserId)))) &&
        !hidden.Contains(x.Id) && !muted.Contains(x.AuthorUserId));
    }
    if (admin && !string.IsNullOrWhiteSpace(request.Status))
    {
      if (!Enum.TryParse<PostStatus>(request.Status, true, out var status) || !Enum.IsDefined(status))
      {
        throw new FeedException("Unknown post status.");
      }
      posts = posts.Where(x => x.Status == status);
    }
    if (author.HasValue)
    {
      posts = posts.Where(x => x.AuthorUserId == author.Value);
    }
    if (saved)
    {
      posts = posts.Where(x => savedIds.Contains(x.Id));
    }
    if (request.Mode == "following")
    {
      posts = posts.Where(x => followed.Contains(x.AuthorUserId));
    }
    if (!string.IsNullOrWhiteSpace(request.Q))
    {
      var term = request.Q.ToLowerInvariant();
      var matchingAuthors = (await Query<User>().Where(x => x.DisplayName.ToLower().Contains(term)).Select(x => x.Id).ToListAsync(ct))
        .Select(x => x.Value).ToList();
      if (term.Length == 33 && term[0] == 'u' && Guid.TryParseExact(term[1..], "N", out var handleId))
      {
        matchingAuthors.Add(handleId);
      }
      var matchingVenues = (await Query<Venue>().Where(x => x.Name.ToLower().Contains(term)).Select(x => x.Id).ToListAsync(ct))
        .Select(x => x.Value).ToArray();
      posts = posts.Where(x => x.Text.ToLower().Contains(term) || matchingAuthors.Contains(x.AuthorUserId) ||
        (x.VenueId.HasValue && matchingVenues.Contains(x.VenueId.Value)));
    }
    if (request.Mode == "nearby")
    {
      var nearby = (await Query<Venue>().Where(x => x.IsActive).ToListAsync(ct))
        .Where(x => Distance(request.Latitude!.Value, request.Longitude!.Value, x.Latitude, x.Longitude) <= request.RadiusKm)
        .Select(x => x.Id.Value).ToArray();
      posts = posts.Where(x => x.VenueId.HasValue && nearby.Contains(x.VenueId.Value));
    }
    var context = JsonSerializer.Serialize(new
    {
      user.UserId,
      request.Mode,
      request.Q,
      request.Latitude,
      request.Longitude,
      request.RadiusKm,
      request.Status,
      author,
      saved,
      admin
    });
    if (request.Cursor != null)
    {
      var position = DecodeCursor(request.Cursor, context);
      posts = paging.Before(posts, position.Timestamp, position.Id);
    }
    var found = await posts.OrderByDescending(x => x.PublishedAt ?? x.CreatedAt).ThenByDescending(x => x.Id)
      .Take(request.Limit + 1).ToListAsync(ct);
    var page = Page(found, x => x.PublishedAt ?? x.CreatedAt, x => x.Id.Value, context, null, request.Limit);

    var mapped = new List<PostDetails>();
    foreach (var p in page.Items)
    {
      mapped.Add(await Details(p, ct));
    }
    return new(mapped, page.NextCursor, page.HasMore);

  }

  private static double Distance(double lat, double lon, double lat2, double lon2)
  {
    var a = Math.Pow(Math.Sin((lat2 - lat) * Math.PI / 360), 2) + Math.Cos(lat * Math.PI / 180) * Math.Cos(lat2 * Math.PI / 180) * Math.Pow(Math.Sin((lon2 - lon) * Math.PI / 360), 2);
    return 6371 * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
  }

  public async Task<CursorPage<PublicProfile>> People(string? q, string? cursor, int limit, CancellationToken ct)
  {
    var query = Query<User>();
    if (!string.IsNullOrWhiteSpace(q))
    {
      var term = q.ToLowerInvariant();
      var handleId = term.StartsWith('u') && Guid.TryParseExact(term[1..], "N", out var parsed) ? new UserId(parsed) : new UserId(Guid.Empty);
      query = query.Where(x => x.DisplayName.ToLower().Contains(term) || x.Id == handleId);
    }
    var page = await QueryPage(query, x => x.CreatedAt, x => x.Id, x => x.Id.Value,
      id => new UserId(id), "people:" + q, cursor, limit, ct);
    var result = new List<PublicProfile>();
    foreach (var p in page.Items)
    {
      result.Add(await Profile(p.Id.Value, ct));
    }
    return new(result, page.NextCursor, page.HasMore);
  }

  public async Task<CursorPage<VenueSummary>> Venues(string? q, string? cursor, int limit, CancellationToken ct)
  {
    var query = Query<Venue>().Where(x => x.IsActive);
    if (!string.IsNullOrWhiteSpace(q))
    {
      var term = q.ToLowerInvariant();
      query = query.Where(x => x.Name.ToLower().Contains(term) || (x.Area != null && x.Area.ToLower().Contains(term)));
    }
    var page = await QueryPage(query, x => x.CreatedAt, x => x.Id, x => x.Id.Value,
      id => new VenueId(id), "venues:" + q, cursor, limit, ct);
    return new(page.Items.Select(x => new VenueSummary(x.Id.Value, x.Name, x.Area, x.Latitude, x.Longitude)).ToList(), page.NextCursor, page.HasMore);
  }

}
