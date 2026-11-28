namespace Cozy.Api.UnitTests.Features.Social;

using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using Cozy.Application.Features.Push;
using Cozy.Domain.Features.Chat;
using Cozy.Infrastructure.Features.Push;
using Cozy.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using Xunit;
using static ChatTestFixture;

public sealed class PushAdmissionSessionTests
{
  [Fact]
  public async Task Lost_admission_session_fails_closed_instead_of_retrying_queries_without_revocation_locks()
  {
    var fault = new AdmissionReconnectFault();
    await using var f = await ChatTestFixture.CreateAsync(fault);
    var room = Success(await f.Start(f.A, f.B));
    var message = Success(await f.Send(f.A, room.Id, Guid.NewGuid()));
    await using var db = f.Database.Open();
    var installation = Guid.NewGuid();
    var secret = new string('s', 48);
    db.Add(new SocialPushDevice { InstallationId = installation, UserId = f.B.Id, Revision = 5,
      SecretHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secret))),
      Platform = "android", Token = "session-test-token", TokenHash = new string('a', 64), PermissionGranted = true });
    await db.SaveChangesAsync(Ct);
    fault.Terminate = async connection =>
    {
      await using var killer = f.Database.Open();
      await killer.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_terminate_backend({connection.ProcessID})", Ct);
    };
    fault.Revoke = async () =>
    {
      await using var revoker = f.Database.Open();
      Success(await new PostgresPushDeviceRevocation(revoker, new PostgresSocialTransactionLocks(revoker))
        .RemoveAsync(f.B.Id.Value, installation, secret, 7, Ct));
    };
    var submits = 0;
    var push = new PostgresSocialPush(db, new Provider(() =>
    {
      fault.Armed = true;
      return new PreparedPushSubmission(_ =>
      {
        submits++;
        return Task.FromResult(PushOutcome.Accepted);
      });
    }), f.Database.Clock);
    await push.QueueAsync(room.Id, message.Sequence, [f.B.Id.Value], Ct);
    f.Database.Clock.Now = f.Database.Clock.Now.AddSeconds(6);
    await push.DispatchAsync(Ct);
    Assert.True(fault.Terminated);
    Assert.True(fault.Revoked);
    Assert.Equal(0, submits);
  }

  private sealed class Provider(Func<PreparedPushSubmission> prepare) : IPushProvider
  {
    public Task<PreparedPushSubmission> PrepareAsync(PushRecipient recipient, CancellationToken ct) => Task.FromResult(prepare());
  }

  private sealed class AdmissionReconnectFault : DbCommandInterceptor
  {
    public bool Armed { get; set; }
    public bool Terminated { get; private set; }
    public bool Revoked { get; private set; }
    public Func<NpgsqlConnection, Task> Terminate { get; set; } = null!;
    public Func<Task> Revoke { get; set; } = null!;
    private int _locks;

    public override async ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData data, int result, CancellationToken ct = default)
    {
      if (Armed && command.CommandText.Contains("pg_advisory_lock(", StringComparison.Ordinal)) _locks++;
      if (Terminated && !Revoked && command.CommandText.StartsWith("UPDATE social_push_jobs SET lease_until", StringComparison.Ordinal))
      {
        Revoked = true;
        await Revoke();
      }
      return result;
    }

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
      CommandEventData data, InterceptionResult<DbDataReader> result, CancellationToken ct = default)
    {
      if (Armed && _locks >= 5 && !Terminated && command.CommandText.Contains("conversation_members", StringComparison.Ordinal))
      {
        Terminated = true;
        await Terminate((NpgsqlConnection)command.Connection!);
      }
      return result;
    }
  }
}
