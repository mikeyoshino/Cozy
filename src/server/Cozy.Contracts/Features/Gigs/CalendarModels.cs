namespace Cozy.Contracts.Features.Gigs;

using System.Text.Json.Serialization;

public sealed record StageOption(Guid Id, string Name);
public sealed record GenreOption(Guid Id, string Name);
public sealed record AddGenre(string Name);
public record CatalogArtist(Guid Id, string Name, bool IsBand, string? ImageUrl,
  IReadOnlyList<Guid> GenreIds, Guid? SourceVenueId, bool IsReviewed, int Version, string? Color = null);
public sealed record CalendarPerformance(Guid Id, DateOnly Date, TimeOnly StartsAt, TimeOnly EndsAt,
  bool StartsNextDay, bool EndsNextDay, Guid StageId, string StageName, IReadOnlyList<Guid> ArtistIds,
  string Title, string? ImageUrl, string? CustomerMessage, string? InternalNote, IReadOnlyList<Guid> GenreIds,
  string Status, int Version, Guid? SeriesId, string? Color = null);
public sealed record CalendarView(string TimeZoneId, IReadOnlyList<StageOption> Stages,
  IReadOnlyList<GenreOption> Genres, IReadOnlyList<CatalogArtist> Artists, IReadOnlyList<CalendarPerformance> Performances);
public sealed record ArtistDetails(string Name, bool IsBand, string? ImageUrl, IReadOnlyList<Guid> GenreIds, int Version = 0,
  [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Color = null);
public sealed record AddStage(string Name);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PerformanceDetails(DateOnly Date, TimeOnly StartsAt, TimeOnly EndsAt,
  Guid StageId, IReadOnlyList<Guid> ArtistIds, string? Title = null, string? ImageUrl = null,
  string? CustomerMessage = null, string? InternalNote = null, IReadOnlyList<Guid>? GenreIds = null,
  bool StartsNextDay = false, DateOnly? RepeatThrough = null, int Version = 0,
  bool ThisAndFollowing = false, IReadOnlyList<PerformanceVersion>? ExpectedOccurrences = null,
  [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Color = null);
public sealed record PerformanceVersion(Guid Id, int Version);
public sealed record CopyPerformance(DateOnly TargetDate, int Version);
public sealed record CopyWeek(DateOnly SourceWeek, DateOnly TargetWeek);
public sealed record MutationResult(IReadOnlyList<Guid> Ids);
public sealed record CancellationFollowUp(Guid GigId, Guid ReservationId, Guid UserId, DateTimeOffset CreatedAt);
public sealed record ApproveArtist(int Version);
