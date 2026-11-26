namespace Cozy.Application.Features.Gigs;

public interface IArtistImageReader
{
  Stream? Open(Guid venueId, string fileName);
}
