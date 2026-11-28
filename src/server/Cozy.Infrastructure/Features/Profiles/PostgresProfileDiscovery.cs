namespace Cozy.Infrastructure.Features.Profiles;

using System.ComponentModel.DataAnnotations.Schema;
using Cozy.Application.Features.Profiles;
using Cozy.Contracts.Features.Genres.GetGenres;
using Cozy.Contracts.Features.Profiles;
using Cozy.Domain.Features.Parties;
using Cozy.Infrastructure.Persistence;
using Npgsql;
using NpgsqlTypes;

public sealed class PostgresProfileDiscovery(
  CozyDbContext db, IProfileDiscoveryCursor cursors, TimeProvider timeProvider) : IProfileDiscovery
{
  internal const string RankingSql = """
    WITH ranked AS (
      SELECT ug.user_id, count(DISTINCT ug.genre_id)::int AS shared_count
      FROM user_genres ug
      JOIN user_genres own ON own.genre_id = ug.genre_id AND own.user_id = @actor
      WHERE ug.user_id <> @actor
        AND NOT EXISTS (
          SELECT 1 FROM user_blocks b
          WHERE (b.blocker_id = @actor AND b.blocked_id = ug.user_id)
             OR (b.blocker_id = ug.user_id AND b.blocked_id = @actor)
        )
      GROUP BY ug.user_id
    )
    SELECT user_id, shared_count
    FROM ranked
    WHERE @cursor_count IS NULL
       OR shared_count < @cursor_count
       OR (shared_count = @cursor_count AND user_id > @cursor_user)
    ORDER BY shared_count DESC, user_id
    LIMIT @limit_plus_one
    """;

  public async Task<DiscoveryPage> DiscoverAsync(
    Guid actor, DiscoveryKey? after, int limit, CancellationToken cancellationToken)
  {
    ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
    ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, 100);
    var ranked = await db.Database.SqlQueryRaw<RankRow>(RankingSql,
      new NpgsqlParameter("actor", NpgsqlDbType.Uuid) { Value = actor },
      new NpgsqlParameter("cursor_count", NpgsqlDbType.Integer) { Value = (object?)after?.SharedCount ?? DBNull.Value },
      new NpgsqlParameter("cursor_user", NpgsqlDbType.Uuid) { Value = (object?)after?.UserId ?? DBNull.Value },
      new NpgsqlParameter("limit_plus_one", NpgsqlDbType.Integer) { Value = limit + 1 })
      .ToListAsync(cancellationToken);
    var page = ranked.Take(limit).ToArray();
    if (page.Length == 0)
      return new DiscoveryPage([], null);

    var projections = await ProjectAsync(actor, page.Select(row => new UserId(row.UserId)).ToArray(), cancellationToken);
    // Keep PostgreSQL UUID ordering; CLR re-sorting is not part of this keyset contract.
    var items = page.Where(row => projections.TryGetValue(row.UserId, out var profile) && profile.SharedGenres.Length > 0)
      .Select(row => projections[row.UserId]).ToArray();
    string? nextCursor = null;
    if (ranked.Count > limit)
    {
      var owner = new UserId(actor);
      var version = await db.UserProfiles.AsNoTracking().Where(profile => profile.UserId == owner)
        .Select(profile => (long?)profile.Version).SingleOrDefaultAsync(cancellationToken) ?? 0;
      // Advance past scanned candidates even when concurrent changes hide some or all of them.
      var last = page[^1];
      nextCursor = cursors.Protect(actor, version, new DiscoveryKey(last.SharedCount, last.UserId));
    }
    return new DiscoveryPage(items, nextCursor);
  }

  public async Task<PublicProfileDto?> PublicAsync(Guid actor, Guid target, CancellationToken cancellationToken)
  {
    var projections = await ProjectAsync(actor, [new UserId(target)], cancellationToken);
    return projections.GetValueOrDefault(target);
  }

  private async Task<Dictionary<Guid, PublicProfileDto>> ProjectAsync(
    Guid actor, UserId[] targets, CancellationToken cancellationToken)
  {
    var owner = new UserId(actor);
    var rows = await (
      from user in db.Users.AsNoTracking()
      join profile in db.UserProfiles.AsNoTracking() on user.Id equals profile.UserId into profiles
      from profile in profiles.DefaultIfEmpty()
      where targets.Contains(user.Id) && !user.SocialRestricted && !db.UserBlocks.Any(block =>
        (block.BlockerId == owner && block.BlockedId == user.Id) ||
        (block.BlockerId == user.Id && block.BlockedId == owner))
      select new
      {
        user.Id, user.DisplayName, Bio = profile == null ? "" : profile.Bio,
        BirthDate = profile == null ? null : profile.BirthDate,
        AvatarMediaId = profile == null ? null : profile.AvatarMediaId,
        FavoriteArtists = profile == null ? Array.Empty<string>() : profile.FavoriteArtists
      }).ToListAsync(cancellationToken);
    var visible = rows.Select(row => row.Id).ToArray();
    if (visible.Length == 0)
      return [];

    var genres = await (
      from preference in db.UserGenres.AsNoTracking()
      join own in db.UserGenres.AsNoTracking() on preference.GenreId equals own.GenreId
      join genre in db.Genres.AsNoTracking() on preference.GenreId equals genre.Id
      where own.UserId == owner && visible.Contains(preference.UserId)
      orderby genre.SortOrder, genre.Slug
      select new { preference.UserId, genre.Id, genre.Slug, genre.Name }).ToListAsync(cancellationToken);
    var shared = genres.ToLookup(genre => genre.UserId);
    // Only explicitly published profile media may appear here, never feed/private uploads.
    var photos = await db.PublicProfilePhotos.AsNoTracking().Where(photo => visible.Contains(photo.UserId) &&
      db.Set<Cozy.Domain.Features.Media.MediaAsset>().Any(media => media.Id == photo.MediaId &&
        media.Purpose == Cozy.Domain.Features.Media.MediaPurpose.PublicProfile && media.Status == Cozy.Domain.Features.Media.MediaStatus.Ready))
      .OrderBy(photo => photo.Position).Select(photo => new { photo.UserId, photo.MediaId })
      .ToListAsync(cancellationToken);
    var published = photos.ToLookup(photo => photo.UserId);
    var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
    return rows.ToDictionary(row => row.Id.Value, row => new PublicProfileDto(
      row.Id.Value, row.DisplayName, row.Bio,
      row.BirthDate is { } date ? PartyAgePolicy.AgeAt(date, today) : null,
      row.AvatarMediaId, published[row.Id].Select(photo => photo.MediaId).ToArray(),
      shared[row.Id].Select(genre => new GenreDto(genre.Id.Value, genre.Slug, genre.Name)).ToArray(), row.FavoriteArtists));
  }

  private sealed class RankRow
  {
    [Column("user_id")]
    public Guid UserId { get; set; }

    [Column("shared_count")]
    public int SharedCount { get; set; }
  }
}
