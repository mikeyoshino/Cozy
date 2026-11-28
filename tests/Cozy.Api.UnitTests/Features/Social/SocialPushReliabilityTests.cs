namespace Cozy.Api.UnitTests.Features.Social;

using Cozy.Application.Features.Push;
using Cozy.Domain.Features.Chat;
using Cozy.Infrastructure.Features.Push;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Xunit;
using static ChatTestFixture;

public sealed class SocialPushReliabilityTests
{
  [Theory]
  [InlineData("{}")]
  [InlineData("{\"project_id\":\"cozy-test\",\"client_email\":\"push@example.com\",\"private_key\":\"invalid pem\"}")]
  public async Task Invalid_provider_account_is_terminal_observable_work_not_an_unhandled_batch_fault(string account)
  {
    await using var f = await ChatTestFixture.CreateAsync();
    await Queue(f, 1);
    var path = Path.GetFullPath(Path.Combine(".artifacts", $"push-account-{Guid.NewGuid():N}.json"));
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    await File.WriteAllTextAsync(path, account, Ct);
    try
    {
      using var http = new HttpClient(new CallbackHandler(_ => throw new InvalidOperationException("Must not submit invalid credentials")));
      var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["Push:Fcm:ServiceAccountPath"] = path }).Build();
      await using var db = f.Database.Open();
      var push = new PostgresSocialPush(db, new FcmAdapter(new FcmPushProvider(http, config)), f.Database.Clock);
      await push.DispatchAsync(Ct);
      var job = await db.Set<SocialPushJob>().AsNoTracking().SingleAsync(Ct);
      Assert.NotNull(job.TerminalCode);
      Assert.Equal("Terminal", job.LastOutcome);
      Assert.Null(job.LeaseId);
    }
    finally { File.Delete(path); }
  }

  [Fact]
  public async Task Duplicate_queue_delivery_preserves_exhaustion_until_a_new_message_arrives()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = await Queue(f, 1);
    await using var db = f.Database.Open();
    await db.Database.ExecuteSqlRawAsync("UPDATE social_push_jobs SET attempts = 20, terminal_code = 'push_retry_exhausted'", Ct);
    var job = await db.Set<SocialPushJob>().AsNoTracking().SingleAsync(Ct);
    var push = new PostgresSocialPush(db, new StubProvider((_, _) => Task.FromResult(PushOutcome.Accepted)), f.Database.Clock);
    await push.QueueAsync(room, job.Sequence, [job.UserId.Value], Ct);
    var exhausted = await db.Set<SocialPushJob>().AsNoTracking().SingleAsync(Ct);
    Assert.Equal("push_retry_exhausted", exhausted.TerminalCode);
    Assert.Equal(20, exhausted.Attempts);
    Success(await f.Send(f.B, room, Guid.NewGuid()));
    var next = Success(await f.Send(f.A, room, Guid.NewGuid()));
    await push.QueueAsync(room, next.Sequence, [job.UserId.Value], Ct);
    var advanced = await db.Set<SocialPushJob>().AsNoTracking().SingleAsync(Ct);
    Assert.Null(advanced.TerminalCode);
    Assert.Equal(0, advanced.Attempts);
  }

  [Fact]
  public async Task Twentieth_expected_transport_failure_is_retained_terminal_with_no_next_claim()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    await Queue(f, 1);
    await using var db = f.Database.Open();
    await db.Database.ExecuteSqlRawAsync("UPDATE social_push_jobs SET attempts = 19", Ct);
    var push = new PostgresSocialPush(db, new StubProvider((_, _) =>
      Task.FromException<PushOutcome>(new IOException("key storage unavailable"))), f.Database.Clock);
    await push.DispatchAsync(Ct);
    var job = await db.Set<SocialPushJob>().AsNoTracking().SingleAsync(Ct);
    Assert.Equal(20, job.Attempts);
    Assert.Equal("push_retry_exhausted", job.TerminalCode);
    Assert.Equal("Retry", job.LastOutcome);
    f.Database.Clock.Now = f.Database.Clock.Now.AddHours(1);
    Assert.Equal(0, await push.DispatchAsync(Ct));
  }

  [Fact]
  public async Task Reclaim_during_provider_preparation_prevents_old_lease_submission()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    await Queue(f, 1);
    await using var db = f.Database.Open();
    var oldSubmissions = 0;
    var replacementSubmissions = 0;
    var provider = new PreparationProvider(async () =>
    {
      f.Database.Clock.Now = f.Database.Clock.Now.AddMinutes(3);
      await using var replacementDb = f.Database.Open();
      var replacement = new PostgresSocialPush(replacementDb, new StubProvider((_, _) =>
      {
        replacementSubmissions++;
        return Task.FromResult(PushOutcome.Accepted);
      }), f.Database.Clock);
      Assert.Equal(1, await replacement.DispatchAsync(Ct));
      return new PreparedPushSubmission(_ =>
      {
        oldSubmissions++;
        return Task.FromResult(PushOutcome.Accepted);
      });
    });
    await new PostgresSocialPush(db, provider, f.Database.Clock).DispatchAsync(Ct);
    Assert.Equal(1, replacementSubmissions);
    Assert.Equal(0, oldSubmissions);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task Revocation_during_delayed_OAuth_prevents_provider_submission(bool reassign)
  {
    await using var f = await ChatTestFixture.CreateAsync();
    await Queue(f, 1);
    var path = Path.GetFullPath(Path.Combine(".artifacts", $"push-account-{Guid.NewGuid():N}.json"));
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    using var key = RSA.Create(2048);
    await File.WriteAllTextAsync(path, JsonSerializer.Serialize(new { project_id = "cozy-test",
      client_email = "push@example.com", private_key = key.ExportPkcs8PrivateKeyPem() }), Ct);
    try
    {
      var submitted = 0;
      using var http = new HttpClient(new CallbackHandler(async request =>
      {
        if (request.RequestUri!.Host == "oauth2.googleapis.com")
        {
          if (reassign)
          {
            await using var other = f.Database.Open();
            await other.Database.ExecuteSqlInterpolatedAsync(
              $"UPDATE social_push_devices SET user_id = {f.Stranger.Id.Value}, revision = revision + 1", Ct);
          }
          else
          {
            using var services = f.Provider(f.B);
            using var scope = services.CreateScope();
            Success(await scope.ServiceProvider.GetRequiredService<Cozy.Application.Features.Chat.Safety.ISocialSafety>()
              .BlockAsync(f.B.Id, f.A.Id.Value, Ct));
          }
          return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"access_token\":\"prepared\"}") };
        }
        submitted++;
        return new HttpResponseMessage(HttpStatusCode.OK);
      }));
      var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["Push:Fcm:ServiceAccountPath"] = path }).Build();
      await using var db = f.Database.Open();
      var push = new PostgresSocialPush(db, new FcmAdapter(new FcmPushProvider(http, config)), f.Database.Clock);
      await push.DispatchAsync(Ct);
      Assert.Equal(0, submitted);
    }
    finally { File.Delete(path); }
  }

  [Fact]
  public async Task Expired_token_retains_device_ownership_and_revision_tombstone()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = await Queue(f, 1);
    await using var db = f.Database.Open();
    var device = await db.Set<SocialPushDevice>().SingleAsync(Ct);
    var push = new PostgresSocialPush(db, new StubProvider((_, _) => Task.FromResult(PushOutcome.Expired)), f.Database.Clock);
    await push.DispatchAsync(Ct);
    db.ChangeTracker.Clear();
    var tombstone = await db.Set<SocialPushDevice>().SingleOrDefaultAsync(Ct);
    Assert.NotNull(tombstone);
    Assert.False(tombstone.PermissionGranted);
    Assert.Equal(device.Revision, tombstone.Revision);
    Assert.Equal(device.SecretHash, tombstone.SecretHash);
    Assert.Equal(f.B.Id, tombstone.UserId);
  }

  [Fact]
  public async Task Retry_on_any_device_dominates_later_expiration()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    await Queue(f, 2);
    await using var db = f.Database.Open();
    var calls = 0;
    var push = new PostgresSocialPush(db, new StubProvider((_, _) =>
      Task.FromResult(++calls == 1 ? PushOutcome.Retry : PushOutcome.Expired)), f.Database.Clock);
    await push.DispatchAsync(Ct);
    var job = await db.Set<SocialPushJob>().AsNoTracking().SingleAsync(Ct);
    Assert.Equal("Retry", job.LastOutcome);
    Assert.Null(job.LeaseId);
    Assert.True(job.NextAttemptAt > f.Database.Clock.Now);
  }

  [Fact]
  public async Task Expected_provider_failure_is_persisted_and_remaining_jobs_continue()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    await Queue(f, 1);
    var room = Success(await f.Start(f.A, f.Stranger));
    var message = Success(await f.Send(f.A, room.Id, Guid.NewGuid()));
    await using var db = f.Database.Open();
    db.Add(Device(f.Stranger.Id, 9));
    await db.SaveChangesAsync(Ct);
    var calls = 0;
    var push = new PostgresSocialPush(db, new StubProvider((_, _) =>
      ++calls == 1 ? Task.FromException<PushOutcome>(new HttpRequestException("transport unavailable")) : Task.FromResult(PushOutcome.Accepted)), f.Database.Clock);
    await push.QueueAsync(room.Id, message.Sequence, [f.Stranger.Id.Value], Ct);
    f.Database.Clock.Now = f.Database.Clock.Now.AddSeconds(6);
    Assert.Equal(2, await push.DispatchAsync(Ct));
    Assert.Equal(2, calls);
    var retained = await db.Set<SocialPushJob>().AsNoTracking().SingleAsync(Ct);
    Assert.Equal("Retry", retained.LastOutcome);
    Assert.Null(retained.LeaseId);
  }

  [Fact]
  public async Task Expired_claim_does_not_submit_other_devices_from_old_worker()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    await Queue(f, 2);
    await using var db = f.Database.Open();
    var calls = 0;
    var push = new PostgresSocialPush(db, new StubProvider((_, _) =>
    {
      calls++;
      f.Database.Clock.Now = f.Database.Clock.Now.AddMinutes(3);
      return Task.FromResult(PushOutcome.Accepted);
    }), f.Database.Clock);
    await push.DispatchAsync(Ct);
    Assert.Equal(1, calls);
  }

  [Fact]
  public async Task Unknown_provider_programming_failure_surfaces_instead_of_becoming_success()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    await Queue(f, 1);
    await using var db = f.Database.Open();
    var push = new PostgresSocialPush(db, new StubProvider((_, _) =>
      Task.FromException<PushOutcome>(new InvalidOperationException("programming fault"))), f.Database.Clock);
    await Assert.ThrowsAsync<InvalidOperationException>(() => push.DispatchAsync(Ct));
    Assert.Single(await db.Set<SocialPushJob>().AsNoTracking().ToArrayAsync(Ct));
  }

  private static async Task<Guid> Queue(ChatTestFixture f, int devices)
  {
    var room = Success(await f.Start(f.A, f.B));
    var message = Success(await f.Send(f.A, room.Id, Guid.NewGuid()));
    await using var db = f.Database.Open();
    for (var i = 0; i < devices; i++) db.Add(Device(f.B.Id, i));
    await db.SaveChangesAsync(Ct);
    var push = new PostgresSocialPush(db, new StubProvider((_, _) => Task.FromResult(PushOutcome.Accepted)), f.Database.Clock);
    await push.QueueAsync(room.Id, message.Sequence, [f.B.Id.Value], Ct);
    f.Database.Clock.Now = f.Database.Clock.Now.AddSeconds(6);
    return room.Id;
  }

  private static SocialPushDevice Device(Cozy.Domain.Features.Identity.UserId user, int index) =>
    new() { InstallationId = Guid.NewGuid(), UserId = user, Revision = 5, SecretHash = new string('a', 64),
      Platform = "android", Token = $"token-{index}", TokenHash = index.ToString("D64"), PermissionGranted = true };

  private sealed class StubProvider(Func<PushRecipient, CancellationToken, Task<PushOutcome>> send) : IPushProvider
  {
    public Task<PreparedPushSubmission> PrepareAsync(PushRecipient recipient, CancellationToken ct) =>
      Task.FromResult(new PreparedPushSubmission(token => send(recipient, token)));
  }

  private sealed class FcmAdapter(FcmPushProvider fcm) : IPushProvider
  {
    public Task<PreparedPushSubmission> PrepareAsync(PushRecipient recipient, CancellationToken ct) => fcm.PrepareAsync(recipient, ct);
  }

  private sealed class CallbackHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
  {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => send(request);
  }

  private sealed class PreparationProvider(Func<Task<PreparedPushSubmission>> prepare) : IPushProvider
  {
    public Task<PreparedPushSubmission> PrepareAsync(PushRecipient recipient, CancellationToken ct) => prepare();
  }
}
