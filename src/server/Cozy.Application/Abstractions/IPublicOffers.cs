namespace Cozy.Application.Abstractions;

using Cozy.Contracts.Features.Promotions;

public interface IPublicOffers
{
  Task<IReadOnlyList<PublicOffer>> ForVenuesAsync(IReadOnlyCollection<Guid> venueIds, CancellationToken ct);
}
