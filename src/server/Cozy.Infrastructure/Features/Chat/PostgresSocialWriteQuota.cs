namespace Cozy.Infrastructure.Features.Chat;

using Cozy.Application.Features.Chat;
using Cozy.Domain.Features.Chat;
using Cozy.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;
using Npgsql;

public sealed class PostgresSocialWriteQuota(
  CozyDbContext db, ISocialTransactionLocks locks, IOptions<SocialWriteQuotaOptions> options) : ISocialWriteQuota
{
  public async Task<SocialQuotaReservation> ReserveAsync(UserId actor, SocialWriteOperation operation, DateTimeOffset now, CancellationToken cancellationToken)
  {
    var transaction = db.Database.CurrentTransaction ??
      throw new InvalidOperationException("Quota reservations require an active unit-of-work transaction.");
    var settings = options.Value;
    var (limit, seconds) = operation switch
    {
      SocialWriteOperation.Send => (settings.SendLimit, 10L),
      SocialWriteOperation.Intro => (settings.IntroLimit, 86400L),
      SocialWriteOperation.Upload => (settings.UploadLimit, 3600L),
      _ => throw new ArgumentOutOfRangeException(nameof(operation))
    };
    await locks.LockAsync($"quota:{actor.Value:N}", cancellationToken);
    var timestamp = now.ToUnixTimeSeconds();
    var bucket = DateTimeOffset.FromUnixTimeSeconds(timestamp - ((timestamp % seconds + seconds) % seconds));
    await using var command = new NpgsqlCommand("""
      INSERT INTO social_write_quotas (user_id, operation, bucket_start, count)
      VALUES (@actor, @operation, @bucket, 1)
      ON CONFLICT (user_id, operation, bucket_start)
      DO UPDATE SET count = social_write_quotas.count + 1
      WHERE social_write_quotas.count < @limit
      RETURNING count
      """, (NpgsqlConnection)db.Database.GetDbConnection(), (NpgsqlTransaction)transaction.GetDbTransaction());
    command.Parameters.AddWithValue("actor", actor.Value);
    command.Parameters.AddWithValue("operation", operation.ToString());
    command.Parameters.AddWithValue("bucket", bucket);
    command.Parameters.AddWithValue("limit", limit);
    var granted = await command.ExecuteScalarAsync(cancellationToken) is not null;
    return new(granted, granted ? 0 : Math.Max(1, (long)Math.Ceiling((bucket.AddSeconds(seconds) - now).TotalSeconds)));
  }
}
