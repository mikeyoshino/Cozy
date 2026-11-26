namespace Cozy.Application.Features.Gigs;

/// <summary>Checks the final state of a single save, copy or series edit while the venue lock is held.</summary>
public static class PerformanceConflicts
{
  public static async Task<string?> FindAsync(IRepository<Gig> gigs, Guid venueId, IReadOnlyList<Gig> changes, CancellationToken ct)
  {
    if (changes.Count == 0)
    {
      return null;
    }

    var first = changes.Min(g => g.StartsAtUtc);
    var last = changes.Max(g => g.EndsAtUtc);
    var stages = changes.Select(g => g.StageId).Distinct().ToArray();
    var artists = changes.SelectMany(g => g.ArtistIds).Distinct().ToArray();
    var replaced = changes.Select(g => g.Id).ToArray();
    var others = await gigs.Query().AsNoTracking().Where(g => g.VenueId == venueId && g.Status == GigStatus.Published
      && !replaced.Contains(g.Id) && g.StartsAtUtc < last && first < g.EndsAtUtc
      && (stages.Contains(g.StageId) || g.ArtistIds.Any(id => artists.Contains(id)))).ToListAsync(ct);

    foreach (var change in changes)
    {
      foreach (var other in others)
      {
        if (change.StartsAtUtc >= other.EndsAtUtc || other.StartsAtUtc >= change.EndsAtUtc)
        {
          continue;
        }

        if (change.StageId == other.StageId)
        {
          return "Another performance is scheduled on this stage at that time.";
        }

        if (change.ArtistIds.Any(other.ArtistIds.Contains))
        {
          return "An artist is already scheduled at this venue at that time.";
        }
      }

      others.Add(change);
    }

    return null;
  }
}
