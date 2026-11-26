namespace Cozy.Club.Api.Features.Identity;

using System.Threading.RateLimiting;

public sealed class OnboardingAttempts : IDisposable
{
  // Studio forwards requests from a shared address. Limit each account independently.
  private readonly PartitionedRateLimiter<string> limiter = PartitionedRateLimiter.Create<string, string>(
    email => RateLimitPartition.GetFixedWindowLimiter(email, _ => new FixedWindowRateLimiterOptions
    {
      PermitLimit = 10,
      Window = TimeSpan.FromMinutes(1)
    }));

  public bool TryAcquire(string normalizedEmail)
  {
    using var lease = limiter.AttemptAcquire(normalizedEmail);
    return lease.IsAcquired;
  }

  public void Dispose() => limiter.Dispose();
}
