namespace Cozy.Infrastructure.Features.Gigs;

using Cozy.Contracts.Features.Gigs;

internal static class ArtistMapping
{
  public static Artist ToLocalArtist(this ArtistDetails details, Guid venueId)
  {
    return Artist.CreateLocal(venueId, details.Name, details.IsBand, details.GenreIds, details.ImageUrl, details.Color);
  }

  public static void ApplyTo(this ArtistDetails details, Artist artist)
  {
    artist.UpdateLocal(details.Name, details.IsBand, details.GenreIds, details.ImageUrl, details.Color);
  }
}
