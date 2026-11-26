namespace Cozy.Application.Features.Gigs;

using Cozy.Contracts.Features.Gigs;

public interface IScheduleService
{
  Task<Result<CalendarView>> Calendar(Guid venueId, DateOnly? from, DateOnly? to, CancellationToken ct);
  Task<Result<IReadOnlyList<CatalogArtist>>> Artists(Guid venueId, string? query, CancellationToken ct);
  Task<Result<IReadOnlyList<GenreOption>>> Genres(Guid venueId, CancellationToken ct);
  Task<Result<GenreOption>> AddGenre(Guid venueId, AddGenre input, CancellationToken ct);
  Task<Result<IReadOnlyList<CancellationFollowUp>>> FollowUps(Guid venueId, Guid gigId, CancellationToken ct);
  Task<Result<IReadOnlyList<PerformanceVersion>>> Occurrences(Guid venueId, Guid gigId, CancellationToken ct);
  Task<Result<IReadOnlyList<CatalogArtist>>> PendingArtists(CancellationToken ct);
  Task<Result<CatalogArtist>> Approve(Guid artistId, int version, CancellationToken ct);
  Task<Result<MutationResult>> SaveArtist(Guid venueId, Guid? artistId, ArtistDetails input, Guid key, CancellationToken ct,
    byte[]? image = null);
  Task<Result<MutationResult>> DeleteArtist(Guid venueId, Guid artistId, int version, Guid key, CancellationToken ct);
  Task<Result<MutationResult>> AddStage(Guid venueId, AddStage input, Guid key, CancellationToken ct);
  Task<Result<MutationResult>> Save(Guid venueId, Guid? gigId, PerformanceDetails input, Guid key, CancellationToken ct);
  Task<Result<MutationResult>> Cancel(Guid venueId, Guid gigId, int version, Guid key, CancellationToken ct);
  Task<Result<MutationResult>> Copy(Guid venueId, Guid gigId, CopyPerformance input, Guid key, CancellationToken ct);
  Task<Result<MutationResult>> CopyWeek(Guid venueId, CopyWeek input, Guid key, CancellationToken ct);
}
