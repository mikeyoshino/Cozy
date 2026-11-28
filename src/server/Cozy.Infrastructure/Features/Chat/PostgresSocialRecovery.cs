namespace Cozy.Infrastructure.Features.Chat;

using Cozy.Domain.Features.Feed;
using Cozy.Infrastructure.Persistence;

public sealed class PostgresSocialRecovery(CozyDbContext db, TimeProvider clock) : ISocialRecovery
{
  public Task<bool> IsAdministratorAsync(UserId actor, CancellationToken ct) =>
    db.Users.AnyAsync(x => x.Id == actor && x.Role == UserRole.Admin, ct);

  public async Task ReplayAsync(UserId actor, string reason, CancellationToken ct)
  {
    await db.ExecuteInTransactionAsync(async () =>
    {
      var now = clock.GetUtcNow();
      await db.Database.ExecuteSqlInterpolatedAsync(
        $"""
        WITH replay AS (SELECT id FROM chat_outbox WHERE terminal_code IS NOT NULL AND published_at IS NULL
          ORDER BY created_at FOR UPDATE SKIP LOCKED LIMIT 100)
        UPDATE chat_outbox o SET terminal_code = NULL, attempts = 0, next_attempt_at = {now}, lease_id = NULL, lease_until = NULL
        FROM replay r WHERE o.id = r.id
        """, ct);
      await db.Database.ExecuteSqlInterpolatedAsync(
        $"""
        WITH replay AS (SELECT conversation_id, user_id FROM social_push_jobs WHERE terminal_code IS NOT NULL
          ORDER BY next_attempt_at FOR UPDATE SKIP LOCKED LIMIT 100)
        UPDATE social_push_jobs j SET terminal_code = NULL, attempts = 0, next_attempt_at = {now}, lease_id = NULL, lease_until = NULL
        FROM replay r WHERE j.conversation_id = r.conversation_id AND j.user_id = r.user_id
        """, ct);
      db.Add(new ModerationAudit { ActorId = actor.Value, TargetId = Guid.NewGuid(), Permission = "SocialRecovery",
        Before = "Terminal", After = "PendingBoundedReplay", Reason = reason });
      await db.SaveChangesAsync(ct);
      return true;
    }, ct);
  }
}
