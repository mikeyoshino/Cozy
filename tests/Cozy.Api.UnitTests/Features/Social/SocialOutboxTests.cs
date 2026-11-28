namespace Cozy.Api.UnitTests.Features.Social;

using Cozy.Domain.Features.Chat;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static ChatTestFixture;

public sealed class SocialOutboxTests
{
  [Fact]
  public async Task Failing_one_message_does_not_release_other_rows_in_the_claim_batch()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    Success(await f.Send(f.A, room.Id, Guid.NewGuid()));
    Success(await f.Send(f.B, room.Id, Guid.NewGuid()));
    using var provider = f.Provider(f.A);
    using var scope = provider.CreateScope();
    var outbox = scope.ServiceProvider.GetRequiredService<Cozy.Application.Features.Chat.ISocialOutbox>();
    var batch = await outbox.ClaimAsync(false, Ct);
    Assert.Equal(2, batch.Length);
    await outbox.FailAsync(batch[0], Ct);
    await using var db = f.Database.Open();
    var healthy = await db.ChatOutbox.AsNoTracking().SingleAsync(x => x.Id == batch[1].Id, Ct);
    Assert.Equal(batch[1].LeaseId, healthy.LeaseId);
    Assert.Equal(1, healthy.Attempts);
    Assert.Null(healthy.TerminalCode);
    await outbox.CompleteAsync(batch[1], Ct);
    Assert.NotNull((await db.ChatOutbox.AsNoTracking().SingleAsync(x => x.Id == batch[1].Id, Ct)).PublishedAt);
  }

  [Fact]
  public async Task Receipt_room_lease_is_worker_only_coalesces_replicas_and_acknowledges_only_tagged_changes()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    Success(await f.Send(f.A, room.Id, Guid.NewGuid()));
    Success(await f.Send(f.B, room.Id, Guid.NewGuid()));
    using var provider = f.Provider(f.B);
    using var scope = provider.CreateScope();
    var reads = scope.ServiceProvider.GetRequiredService<Cozy.Application.Features.Chat.IChatReceipts>();
    Success(await reads.MarkAsync(room.Id, f.B.Id, 1, Ct));
    await using var db = f.Database.Open();
    Assert.Equal(0, await db.ConversationReceiptLeases.CountAsync(Ct));
    var outbox = scope.ServiceProvider.GetRequiredService<Cozy.Application.Features.Chat.ISocialOutbox>();
    var first = Assert.Single(await outbox.ClaimAsync(true, Ct));
    using var replica = f.Provider(f.A);
    using var otherScope = replica.CreateScope();
    Assert.Empty(await otherScope.ServiceProvider.GetRequiredService<Cozy.Application.Features.Chat.ISocialOutbox>().ClaimAsync(true, Ct));
    Success(await reads.MarkAsync(room.Id, f.B.Id, 2, Ct));
    await outbox.CompleteAsync(first, Ct);
    Assert.Equal(1, await db.ChatOutbox.CountAsync(x => x.Kind == ChatOutboxKind.ReceiptsChanged && x.PublishedAt == null, Ct));
    Assert.Empty(await outbox.ClaimAsync(true, Ct));
    f.Database.Clock.Now = f.Database.Clock.Now.AddSeconds(2);
    Assert.Single(await outbox.ClaimAsync(true, Ct));
  }

  [Fact]
  public async Task Hub_has_no_client_selected_rooms_or_write_methods()
  {
    var hub = typeof(Cozy.Api.Features.Chat.ChatController).Assembly.GetType("Cozy.Api.Features.Chat.SocialHub");
    Assert.NotNull(hub);
    Assert.DoesNotContain(hub.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance |
      System.Reflection.BindingFlags.DeclaredOnly), x => x.Name is not ("OnConnectedAsync" or "OnDisconnectedAsync"));
  }

  [Fact]
  public async Task Outbox_claims_are_exclusive_and_expired_claims_retry_without_deleting_work()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    Success(await f.Send(f.A, room.Id, Guid.NewGuid()));
    var type = typeof(Cozy.Application.DependencyInjection).Assembly.GetType("Cozy.Application.Features.Chat.ISocialOutbox");
    Assert.NotNull(type);
    using var provider = f.Provider(f.A);
    using var scope = provider.CreateScope();
    var port = scope.ServiceProvider.GetRequiredService(type);
    var claim = type.GetMethod("ClaimAsync");
    Assert.NotNull(claim);
    var task = (Task)claim.Invoke(port, [false, Ct])!;
    await task;
    var first = (Array)task.GetType().GetProperty("Result")!.GetValue(task)!;
    Assert.Single(first.Cast<object>());
    task = (Task)claim.Invoke(port, [false, Ct])!;
    await task;
    Assert.Empty(((Array)task.GetType().GetProperty("Result")!.GetValue(task)!).Cast<object>());
    await using var db = f.Database.Open();
    await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE chat_outbox SET lease_until = {f.Database.Clock.Now.AddMinutes(-1)}", Ct);
    task = (Task)claim.Invoke(port, [false, Ct])!;
    await task;
    Assert.Single(((Array)task.GetType().GetProperty("Result")!.GetValue(task)!).Cast<object>());
    Assert.Equal(1, await db.ChatOutbox.CountAsync(x => x.PublishedAt == null && x.Kind == ChatOutboxKind.MessageSaved, Ct));
  }
}
