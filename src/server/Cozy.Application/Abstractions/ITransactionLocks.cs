namespace Cozy.Application.Abstractions;

public interface ITransactionLocks
{
  Task LockVenueAsync(Guid venueId, CancellationToken ct);
  Task LockArtistCatalogAsync(CancellationToken ct);
  Task LockPaymentAsync(string transactionId, CancellationToken ct);
}
