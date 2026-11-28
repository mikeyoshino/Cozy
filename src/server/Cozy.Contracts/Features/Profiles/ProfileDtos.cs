namespace Cozy.Contracts.Features.Profiles;

public sealed record OwnProfileDto(
  Guid UserId,
  string DisplayName,
  string Bio,
  DateOnly? BirthDate,
  Guid[] GenreIds,
  Guid? AvatarMediaId,
  Guid[] PublicPhotoIds,
  long Version,
  bool NeedsPreferences,
  bool NeedsBirthDate,
  string[]? FavoriteArtists = null);

public sealed record PublicProfileDto(
  Guid UserId,
  string DisplayName,
  string Bio,
  int? SelfDeclaredAge,
  Guid? AvatarMediaId,
  Guid[] PublicPhotoIds,
  Cozy.Contracts.Features.Genres.GetGenres.GenreDto[] SharedGenres,
  string[]? FavoriteArtists = null);

public sealed record DiscoveryPage(PublicProfileDto[] Items, string? NextCursor);
