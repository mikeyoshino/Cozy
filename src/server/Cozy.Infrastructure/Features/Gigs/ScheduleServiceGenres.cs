namespace Cozy.Infrastructure.Features.Gigs;

using System.Security.Cryptography;
using System.Text;
using Cozy.Contracts.Club;
using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Gigs;

public sealed partial class ScheduleService
{
  public async Task<Result<GenreOption>> AddGenre(Guid venueId, AddGenre input, CancellationToken ct)
  {
    if (!await access.HasPermissionAsync(caller.UserId, venueId, ClubPermission.ArtistsManage, ct))
    {
      return ApiError.From(CommonErrorCode.Forbidden);
    }

    var name = input.Name?.Trim().Normalize();
    if (string.IsNullOrEmpty(name) || name.Length > 120 || name.Any(char.IsControl))
    {
      return ApiError.From(CommonErrorCode.ValidationFailed, "Enter a genre name of 1 to 120 characters without control characters.");
    }

    var normalizedName = name.ToLowerInvariant();
    // The domain requires ASCII slugs. Hash the normalized name so every script has a stable identifier.
    var slug = "genre-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalizedName)));
    return await unitOfWork.ExecuteInTransactionAsync(async () =>
    {
      // Genres belong to the shared catalog, so creations from different venues must serialize.
      await locks.LockArtistCatalogAsync(ct);
      var genres = genreRepository.Query().AsNoTracking();
      var existing = await genres.Where(g => g.Slug == slug || g.Name.ToLower() == normalizedName)
        .OrderBy(g => g.SortOrder).ThenBy(g => g.Id).FirstOrDefaultAsync(ct);
      if (existing != null)
      {
        return new GenreOption(existing.Id.Value, existing.Name);
      }

      var lastOrder = await genres.MaxAsync(g => (int?)g.SortOrder, ct) ?? 0;
      var genre = Genre.Create(slug, name, lastOrder + 1);
      genreRepository.Add(genre);
      var option = new GenreOption(genre.Id.Value, genre.Name);
      Audit(venueId, "genre.create", genre.Id.Value, null, option);
      await unitOfWork.SaveChangesAsync(ct);
      return option;
    }, ct);
  }
}
