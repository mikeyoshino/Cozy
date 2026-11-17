namespace Cozy.Application.Abstractions;

public interface IGigRepository
{
  Task<Gig?> GetAsync(GigId id, CancellationToken cancellationToken);

  Task<IReadOnlyList<Gig>> ForVenueAsync(
    Guid venueId,
    DateOnly from,
    DateOnly to,
    CancellationToken cancellationToken);

  void Add(Gig gig);
}
