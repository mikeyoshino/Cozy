namespace Cozy.Infrastructure.Features.Gigs;

using System.Security.Cryptography;
using System.Text.Json;
using Cozy.Application.Features.Gigs;
using Cozy.Contracts.Club;
using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Gigs;
using Cozy.Domain.Common;
using Cozy.Domain.Features.Promotions;
using Cozy.Infrastructure.Features.Artists;
using Cozy.Infrastructure.Features.VenueMemberships;
using Npgsql;

public sealed partial class ScheduleService(IUnitOfWork unitOfWork, ITransactionLocks locks, ICurrentUser caller, IClubAccess access,
  TimeProvider clock, ArtistImageStore images)
  : IScheduleService
{
  private readonly IRepository<Artist> artistRepository = unitOfWork.Repository<Artist>();
  private readonly IRepository<ClubAuditEntry> clubAuditEntryRepository = unitOfWork.Repository<ClubAuditEntry>();
  private readonly IRepository<Genre> genreRepository = unitOfWork.Repository<Genre>();
  private readonly IRepository<Gig> gigRepository = unitOfWork.Repository<Gig>();
  private readonly IRepository<PerformanceFollowUp> performanceFollowUpRepository = unitOfWork.Repository<PerformanceFollowUp>();
  private readonly IRepository<PromotionReservation> promotionReservationRepository = unitOfWork.Repository<PromotionReservation>();
  private readonly IRepository<ScheduleReceipt> scheduleReceiptRepository = unitOfWork.Repository<ScheduleReceipt>();
  private readonly IRepository<Ticket> ticketRepository = unitOfWork.Repository<Ticket>();
  private readonly IRepository<TicketType> ticketTypeRepository = unitOfWork.Repository<TicketType>();
  private readonly IRepository<Venue> venueRepository = unitOfWork.Repository<Venue>();
  private readonly IRepository<VenueStage> venueStageRepository = unitOfWork.Repository<VenueStage>();

  private sealed class ScheduleFailure(CommonErrorCode code, string message) : Exception(message)
  {
    public ApiError Error => ApiError.From(code, Message);
  }

  private async Task Require(Guid venueId, ClubPermission permission, CancellationToken ct)
  {
    if (!await access.HasPermissionAsync(caller.UserId, venueId, permission, ct))
    {
      throw new ScheduleFailure(CommonErrorCode.Forbidden, "You do not have permission at this venue.");
    }
  }

  private IQueryable<Artist> Catalog(Guid venueId) =>
    artistRepository.Query().Where(a => a.IsReviewed || a.SourceVenueId == venueId);

  private CalendarPerformance Row(Gig g) =>
    new(g.Id.Value, g.Date, g.StartsAt, g.EndsAt, g.StartsNextDay, g.EndsNextDay, g.StageId, g.StageId == g.VenueId ? Gig.MainStageName : g.StageName,
      g.ArtistIds.ToArray(), g.Title, g.ImageUrl, g.CustomerMessage, g.InternalNote, g.GenreIds.ToArray(),
      g.Status == GigStatus.Published && g.EndsAtUtc <= clock.GetUtcNow() ? "Ended" : g.Status.ToString(),
      g.Version, g.SeriesId, g.Color);

  public async Task<Result<IReadOnlyList<CatalogArtist>>> Artists(Guid venueId, string? query, CancellationToken ct)
  {
    if (!await access.HasAnyPermissionAsync(caller.UserId, venueId, ClubPermissionGroups.ArtistCatalogReader, ct))
    {
      return ApiError.From(CommonErrorCode.Forbidden);
    }

    var rows = Catalog(venueId).AsNoTracking();
    if (!string.IsNullOrWhiteSpace(query))
    {
      rows = rows.Where(a => a.Name.ToLower().Contains(query.Trim().ToLower()));
    }

    return (await rows.OrderBy(a => a.Name).ToListAsync(ct)).Select(artist => new CatalogArtistResponse(artist)).ToArray();
  }

  public async Task<Result<IReadOnlyList<GenreOption>>> Genres(Guid venueId, CancellationToken ct)
  {
    if (!await access.HasAnyPermissionAsync(caller.UserId, venueId, ClubPermissionGroups.ArtistCatalogReader, ct))
    {
      return ApiError.From(CommonErrorCode.Forbidden);
    }

    return (await genreRepository.Query().AsNoTracking().OrderBy(g => g.SortOrder).ToListAsync(ct))
      .Select(g => new GenreOption(g.Id.Value, g.Name)).ToArray();
  }

  public async Task<Result<CalendarView>> Calendar(Guid venueId, DateOnly? from, DateOnly? to, CancellationToken ct)
  {
    if (!await access.HasPermissionAsync(caller.UserId, venueId, ClubPermission.ScheduleView, ct))
    {
      return ApiError.From(CommonErrorCode.Forbidden);
    }

    var venue = await venueRepository.Query().AsNoTracking().SingleAsync(v => v.Id == new VenueId(venueId), ct);
    var first = from ?? PerformanceTime.ServiceDate(clock.GetUtcNow(), venue.TimeZoneId);
    var last = to ?? first.AddDays(30);

    if (last < first || last.DayNumber - first.DayNumber > 366)
    {
      return ApiError.From(CommonErrorCode.ValidationFailed);
    }

    var stages = await venueStageRepository.Query().Where(s => s.VenueId == venueId).OrderBy(s => s.Name)
      .Select(s => new StageOption(s.Id, s.Name)).ToListAsync(ct);
    stages.Insert(0, new StageOption(venueId, Gig.MainStageName));
    var genres = (await genreRepository.Query().AsNoTracking().OrderBy(g => g.SortOrder).ToListAsync(ct))
      .Select(g => new GenreOption(g.Id.Value, g.Name)).ToList();
    var artists = (await Catalog(venueId).AsNoTracking().OrderBy(a => a.Name).ToListAsync(ct)).Select(artist => new CatalogArtistResponse(artist)).ToList();
    var gigs = await gigRepository.Query().AsNoTracking().Where(g => g.VenueId == venueId && g.Date >= first && g.Date <= last)
      .OrderBy(g => g.StartsAtUtc).ToListAsync(ct);
    return new CalendarView(venue.TimeZoneId, stages, genres, artists, gigs.Select(Row).ToList());
  }

  public Task<Result<MutationResult>> SaveArtist(Guid venueId, Guid? artistId, ArtistDetails input, Guid key, CancellationToken ct,
    byte[]? image = null)
  {
    if (image is { Length: 0 or > ArtistImageUpload.MaxBytes })
    {
      return Task.FromResult<Result<MutationResult>>(ApiError.From(CommonErrorCode.ValidationFailed, "Select a JPG or PNG image up to 5 MB."));
    }

    string? fileName = null;
    if (image is not null)
    {
      var extension = ArtistImageFormat.Extension(image);
      if (extension is null)
      {
        return Task.FromResult<Result<MutationResult>>(ApiError.From(CommonErrorCode.ValidationFailed, "The image must be a valid JPG or PNG file."));
      }

      fileName = ArtistImageStore.FileName(image, extension);
      input = input with { ImageUrl = ArtistImageStore.ImageUrl(venueId, fileName) };
    }

    return Mutate(venueId, key, ClubPermission.ArtistsManage, new { Artist = artistId, input }, async () =>
    {
      CheckText(input.Name, 160, true);
      CheckColor(input.Color);
      await CheckGenres(input.GenreIds, ct);

      if (input.GenreIds is not { Count: > 0 })
      {
        throw Invalid("Select a genre.");
      }

      await locks.LockArtistCatalogAsync(ct);
      var name = input.Name.Trim().Normalize();
      var normalized = name.ToLowerInvariant();
      var currentId = new ArtistId(artistId.GetValueOrDefault());
      if (await Catalog(venueId).AnyAsync(a => a.Id != currentId && a.Name.Trim().ToLower() == normalized, ct))
      {
        throw Conflict("An artist with this name already exists in the catalog.");
      }

      input = input with { Name = name };
      Artist artist;
      CatalogArtist? before = null;
      if (artistId is Guid id)
      {
        artist = await FindEditableArtist(venueId, id, ct);
        CheckVersion(input.Version, artist.Version);
        before = new CatalogArtistResponse(artist);
        CheckArtistImage(input.ImageUrl, venueId, fileName, artist.ImageUrl);
        input.ApplyTo(artist);
      }
      else
      {
        CheckArtistImage(input.ImageUrl, venueId, fileName, null);
        artist = input.ToLocalArtist(venueId);
        artistRepository.Add(artist);
      }

      Audit(venueId, "artist.save", artist.Id.Value, before, new CatalogArtistResponse(artist));
      if (fileName is not null && image is not null)
      {
        await images.WriteAsync(venueId, fileName, image, ct);
      }
      return [artist.Id.Value];
    }, ct);
  }

  private async Task<Artist> FindEditableArtist(Guid venueId, Guid artistId, CancellationToken ct)
  {
    return await artistRepository.Query().SingleOrDefaultAsync(a => a.Id == new ArtistId(artistId)
      && a.SourceVenueId == venueId && !a.IsReviewed, ct) ?? throw Missing();
  }

  public Task<Result<MutationResult>> DeleteArtist(Guid venueId, Guid artistId, int version, Guid key, CancellationToken ct)
  {
    return Mutate(venueId, key, ClubPermission.ArtistsManage, new { DeleteArtist = artistId, version }, async () =>
    {
      await locks.LockArtistCatalogAsync(ct);
      var artist = await FindEditableArtist(venueId, artistId, ct);
      CheckVersion(version, artist.Version);

      if (await gigRepository.Query().AnyAsync(gig => gig.ArtistIds.Contains(artistId), ct))
      {
        throw Conflict("This artist is linked to a performance.");
      }

      Audit(venueId, "artist.delete", artistId, new CatalogArtistResponse(artist), null);
      artistRepository.Remove(artist);
      return [artistId];
    }, ct);
  }

  private static void CheckArtistImage(string? url, Guid venueId, string? uploadedName, string? existingUrl)
  {
    if (url is not null && url.StartsWith("/media/artists/", StringComparison.Ordinal))
    {
      if (uploadedName is null && (url != existingUrl || !ArtistImageStore.IsVenueImageUrl(venueId, url)))
      {
        throw Invalid("The stored artist image is invalid.");
      }
      return;
    }

    CheckImage(url);
  }

  public Task<Result<MutationResult>> AddStage(Guid venueId, AddStage input, Guid key, CancellationToken ct) =>
    Mutate(venueId, key, ClubPermission.StagesManage, new { Stage = input }, async () =>
    {
      CheckText(input.Name, 100, true);
      var name = input.Name.Trim();

      // Reserve the legacy main-stage name used in existing venues as well.
      if (name == Gig.MainStageName || name == "เวทีหลัก" || await venueStageRepository.Query().AnyAsync(s => s.VenueId == venueId && s.Name == name, ct))
      {
        throw Conflict("A stage with this name already exists.");
      }

      var stage = new VenueStage { Name = name, VenueId = venueId };
      venueStageRepository.Add(stage);
      Audit(venueId, "stage.create", stage.Id, null, stage.Name);
      return [stage.Id];
    }, ct);

  private async Task<Result<MutationResult>> Mutate(Guid venueId, Guid key, ClubPermission permission, object request,
    Func<Task<Guid[]>> action, CancellationToken ct)
  {
    if (key == Guid.Empty)
    {
      return ApiError.From(CommonErrorCode.ValidationFailed, "The Idempotency-Key header is required.");
    }

    var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(request)));
    try
    {
      return await unitOfWork.ExecuteInTransactionAsync(async () =>
      {
        // Serialize retries, series membership and overlapping bulk edits in this branch.
        await locks.LockVenueAsync(venueId, ct);
        await Require(venueId, permission, ct);
        var receipt = await scheduleReceiptRepository.FindByKeyAsync([venueId, caller.UserId, key], ct);

        if (receipt != null)
        {
          if (receipt.RequestHash != hash)
          {
            throw Conflict("The idempotency key was already used with different data.");
          }

          return new MutationResult(receipt.ResultIds);
        }

        var ids = await action();
        scheduleReceiptRepository.Add(new ScheduleReceipt { VenueId = venueId, ActorId = caller.UserId, Key = key, RequestHash = hash, ResultIds = ids });
        await unitOfWork.SaveChangesAsync(ct);
        return new MutationResult(ids);
      }, ct);
    }
    catch (ScheduleFailure failure) { return failure.Error; }
    catch (DomainException failure) { return ApiError.From(CommonErrorCode.ValidationFailed, failure.Message); }
    catch (DbUpdateConcurrencyException) { return ApiError.From(CommonErrorCode.Conflict); }
    catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: "23P01" or "23505" })
    { return ApiError.From(CommonErrorCode.Conflict, "A duplicate record or overlapping performance exists on this stage."); }
  }

  private void Audit(Guid venueId, string action, Guid id, object? before, object? after) =>
    clubAuditEntryRepository.Add(ClubAuditEntry.Record(venueId, caller.UserId, action, id, before, after));

  private async Task CheckGenres(IReadOnlyList<Guid>? ids, CancellationToken ct)
  {
    if (ids is not { Count: > 0 })
    {
      return;
    }

    var wanted = ids.Distinct().Select(g => new GenreId(g)).ToArray();

    if (await genreRepository.Query().CountAsync(g => wanted.Contains(g.Id), ct) != wanted.Length)
    {
      throw Invalid("The selected genre was not found.");
    }
  }

  private static void CheckColor(string? color)
  {
    if (color != null && (color.Length != 7 || color[0] != '#' || color.AsSpan(1).ContainsAnyExcept("0123456789abcdefABCDEF")))
    {
      throw Invalid("Enter a color in #RRGGBB format.");
    }
  }

  private static void CheckImage(string? imageUrl)
  {
    CheckText(imageUrl, 500);

    if (!string.IsNullOrWhiteSpace(imageUrl) && (!Uri.TryCreate(imageUrl, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)))
    {
      throw Invalid("The image URL must use HTTP or HTTPS.");
    }
  }

  private static void CheckText(string? value, int max, bool required = false)
  {
    if ((required && string.IsNullOrWhiteSpace(value)) || value?.Length > max)
    {
      throw Invalid("The text is invalid.");
    }
  }

  private static void CheckVersion(int expected, int actual)
  {
    if (expected != actual)
    {
      throw Conflict("The record has changed. Reload it and try again.");
    }
  }

  private static ScheduleFailure Invalid(string message) => new(CommonErrorCode.ValidationFailed, message);
  private static ScheduleFailure Conflict(string message) => new(CommonErrorCode.Conflict, message);
  private static ScheduleFailure Missing() => new(CommonErrorCode.NotFound, "The item was not found at this venue.");
}
