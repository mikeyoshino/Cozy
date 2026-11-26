namespace Cozy.Infrastructure.Features.Gigs;

using Cozy.Contracts.Features.Gigs;

internal sealed record CatalogArtistResponse : CatalogArtist
{
  public CatalogArtistResponse(Artist artist)
    : base(
      Id: artist.Id.Value,
      Name: artist.Name,
      IsBand: artist.IsBand,
      ImageUrl: artist.ImageUrl,
      GenreIds: artist.GenreIds.ToArray(),
      SourceVenueId: artist.SourceVenueId,
      IsReviewed: artist.IsReviewed,
      Version: artist.Version,
      Color: artist.Color)
  {
  }
}
