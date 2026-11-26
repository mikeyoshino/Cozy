namespace Cozy.Infrastructure.Features.Gigs;

using Cozy.Contracts.Club;
using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Gigs;

public sealed partial class ScheduleService
{
  public async Task<Result<IReadOnlyList<CancellationFollowUp>>> FollowUps(Guid venueId, Guid gigId, CancellationToken ct)
  {
    if (!await access.HasPermissionAsync(caller.UserId, venueId, ClubPermission.ScheduleCancel, ct))
    {
      return ApiError.From(CommonErrorCode.Forbidden);
    }

    return await performanceFollowUpRepository.Query().AsNoTracking().Where(r => r.VenueId == venueId && r.GigId == gigId
        && r.Kind == "CancellationReview").OrderBy(r => r.CreatedAt)
      .Select(r => new CancellationFollowUp(r.GigId, r.ReservationId, r.UserId, r.CreatedAt)).ToArrayAsync(ct);
  }

  public async Task<Result<IReadOnlyList<CatalogArtist>>> PendingArtists(CancellationToken ct)
  {
    if (!caller.IsAuthenticated || caller.Role != "Admin")
    {
      return ApiError.From(CommonErrorCode.Forbidden);
    }

    var rows = await artistRepository.Query().AsNoTracking().Where(a => !a.IsReviewed && a.SourceVenueId != null)
      .OrderBy(a => a.CreatedAt).ThenBy(a => a.Id).ToListAsync(ct);
    return rows.Select(artist => new CatalogArtistResponse(artist)).ToArray();
  }

  public async Task<Result<CatalogArtist>> Approve(Guid artistId, int version, CancellationToken ct)
  {
    if (!caller.IsAuthenticated || caller.Role != "Admin")
    {
      return ApiError.From(CommonErrorCode.Forbidden);
    }

    try
    {
      return await unitOfWork.ExecuteInTransactionAsync(async () =>
      {
        await locks.LockArtistCatalogAsync(ct);
        var artist = await artistRepository.Query().SingleOrDefaultAsync(a => a.Id == new ArtistId(artistId) && a.SourceVenueId != null, ct)
          ?? throw Missing();

        if (artist.IsReviewed && artist.Version == version + 1)
        {
          return new CatalogArtistResponse(artist);
        }

        CheckVersion(version, artist.Version);

        if (artist.IsReviewed)
        {
          return new CatalogArtistResponse(artist);
        }

        if (await artistRepository.Query().AnyAsync(a => a.IsReviewed && a.Name.Trim().ToLower() == artist.Name.Trim().ToLower(), ct))
        {
          throw Conflict("An artist with this name already exists in the shared catalog.");
        }

        var before = new CatalogArtistResponse(artist);
        artist.ApproveForCatalog();
        var approved = new CatalogArtistResponse(artist);
        Audit(artist.SourceVenueId!.Value, "artist.approved", artistId, before, approved);
        await unitOfWork.SaveChangesAsync(ct);
        return approved;
      }, ct);
    }
    catch (ScheduleFailure e) { return e.Error; }
    catch (DbUpdateConcurrencyException) { return ApiError.From(CommonErrorCode.Conflict); }
  }
}
