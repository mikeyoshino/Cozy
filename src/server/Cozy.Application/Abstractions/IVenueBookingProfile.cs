namespace Cozy.Application.Abstractions;

public sealed record VenueBookingProfile(string? CoverImageUrl, string? DisplayHours);
public interface IVenueBookingProfile
{
  Task<VenueBookingProfile> ReadAsync(Guid venueId, string zone, CancellationToken ct);
}
