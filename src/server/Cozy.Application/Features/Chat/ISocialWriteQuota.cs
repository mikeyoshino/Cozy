namespace Cozy.Application.Features.Chat;

using Cozy.Domain.Features.Chat;

public interface ISocialWriteQuota
{
  Task<SocialQuotaReservation> ReserveAsync(UserId actor, SocialWriteOperation operation, DateTimeOffset now, CancellationToken cancellationToken);
}

public sealed record SocialQuotaReservation(bool Granted, long RetryAfterSeconds);
