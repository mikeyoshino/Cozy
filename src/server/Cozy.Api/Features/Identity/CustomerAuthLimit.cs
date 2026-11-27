namespace Cozy.Api.Features.Identity;

using System.Threading.RateLimiting;

public static class CustomerAuthLimit
{
  public const string Policy = "customer-auth";

  public static void AddCustomerAuthLimit(this IServiceCollection services) =>
    services.AddRateLimiter(options =>
    {
      options.AddPolicy(Policy, context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    });
}
