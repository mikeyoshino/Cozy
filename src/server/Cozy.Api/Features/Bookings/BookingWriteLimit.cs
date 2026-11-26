namespace Cozy.Api.Features.Bookings;

using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;

internal static class BookingWriteLimit
{
  internal const string Policy = "customer-booking-writes";

  internal static void AddBookingWriteLimit(this IServiceCollection services)
  {
    services.AddRateLimiter(options =>
    {
      options.AddPolicy<Guid>(Policy, context =>
      {
        if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var account) || account == Guid.Empty)
        {
          return RateLimitPartition.GetNoLimiter(Guid.Empty);
        }
        return RateLimitPartition.GetFixedWindowLimiter(account, _ => new FixedWindowRateLimiterOptions
        {
          PermitLimit = 20,
          Window = TimeSpan.FromMinutes(1),
          QueueLimit = 0
        });
      });
      options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
      options.OnRejected = async (context, ct) =>
      {
        var response = context.HttpContext.Response;
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
          response.Headers.RetryAfter = Math.Max(1, Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        }
        await response.WriteAsJsonAsync(ApiResponse<object>.Fail(ApiError.From(CommonErrorCode.TooManyRequests)), ct);
      };
    });
  }
}
