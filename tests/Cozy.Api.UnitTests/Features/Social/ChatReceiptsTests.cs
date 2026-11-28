namespace Cozy.Api.UnitTests.Features.Social;

using Cozy.Contracts.Features.Chat;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static ChatTestFixture;

public sealed class ChatReceiptsTests
{
  [Fact]
  public async Task Read_is_monotonic_atomic_and_never_invents_history_or_a_receipt()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    Success(await f.Send(f.A, room.Id, Guid.NewGuid()));
    Success(await f.Send(f.B, room.Id, Guid.NewGuid()));
    Assert.Equal(2L, Success(await Read(f, f.B, room.Id, 2)).Sequence);
    Assert.Equal(2L, Success(await Read(f, f.B, room.Id, 1)).Sequence);
    Assert.False((await Read(f, f.B, room.Id, 3)).IsSuccess);
    Assert.False((await Read(f, f.Stranger, room.Id, 1)).IsSuccess);
    await Assert.ThrowsAsync<Cozy.Application.Common.Behaviors.CozyValidationException>(() => Read(f, f.B, room.Id, 0));
    await using var db = f.Database.Open();
    Assert.Equal(2L, (await db.ConversationMembers.SingleAsync(m => m.ConversationId == room.Id && m.UserId == f.B.Id, Ct)).ReadSequence);
    Assert.Equal(1, await db.ChatOutbox.CountAsync(o => o.Kind == Cozy.Domain.Features.Chat.ChatOutboxKind.ReceiptsChanged, Ct));
    var receipt = Success(await Receipts(f, f.A, room.Id, 1));
    Assert.Equal(1L, receipt.EligibleCount);
    Assert.Equal(1L, receipt.ReadCount);
    Assert.Equal(f.B.Id.Value, Assert.Single(receipt.Items).UserId);
  }

  [Fact]
  public async Task Concurrent_reader_updates_emit_only_committed_increasing_cursors()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    Success(await f.Send(f.A, room.Id, Guid.NewGuid()));
    Success(await f.Send(f.B, room.Id, Guid.NewGuid()));
    await Task.WhenAll(Enumerable.Range(0, 12).Select(i => Read(f, f.B, room.Id, i % 2 + 1)));
    await using var db = f.Database.Open();
    Assert.Equal(2L, (await db.ConversationMembers.SingleAsync(m => m.ConversationId == room.Id && m.UserId == f.B.Id, Ct)).ReadSequence);
    var rows = await db.ChatOutbox.Where(o => o.Kind == Cozy.Domain.Features.Chat.ChatOutboxKind.ReceiptsChanged).ToArrayAsync(Ct);
    Assert.InRange(rows.Length, 1, 2);
    Assert.Equal(rows.Length, rows.Select(o => o.Sequence).Distinct().Count());
  }

  [Fact]
  public async Task Rejoined_baselines_do_not_count_as_read_and_foreign_cursors_are_rejected()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    Success(await f.Send(f.A, room.Id, Guid.NewGuid()));
    Success(await f.Send(f.B, room.Id, Guid.NewGuid()));
    await using var db = f.Database.Open();
    await db.Database.ExecuteSqlInterpolatedAsync(
      $"UPDATE conversation_members SET joined_at_sequence = 2, read_sequence = 2, generation = 2 WHERE conversation_id = {room.Id} AND user_id = {f.B.Id.Value}", Ct);
    var receipt = Success(await Receipts(f, f.A, room.Id, 1));
    Assert.Equal(0L, receipt.EligibleCount);
    Assert.Equal(0L, receipt.ReadCount);
    Assert.Empty(receipt.Items);
    Assert.False((await Read(f, f.B, room.Id, 1)).IsSuccess);
    Assert.False((await Receipts(f, f.B, room.Id, 1)).IsSuccess);
  }

  private static async Task<Cozy.Contracts.Common.Result<ReadReceiptDto>> Read(
    ChatTestFixture f, Cozy.Domain.Features.Identity.User user, Guid room, long sequence)
  {
    using var provider = f.Provider(user);
    using var scope = provider.CreateScope();
    return await Dispatch<ReadReceiptDto>(scope.ServiceProvider, Contract("MarkRead.MarkReadCommand", room, sequence));
  }

  private static async Task<Cozy.Contracts.Common.Result<ReceiptPage>> Receipts(
    ChatTestFixture f, Cozy.Domain.Features.Identity.User user, Guid room, long sequence, string? cursor = null)
  {
    using var provider = f.Provider(user);
    using var scope = provider.CreateScope();
    return await Dispatch<ReceiptPage>(scope.ServiceProvider, Contract("GetReceipts.GetReceiptsQuery", room, sequence, cursor, 30));
  }

  private static object Contract(string name, params object?[] args)
  {
    var type = typeof(ConversationDto).Assembly.GetType($"Cozy.Contracts.Features.Chat.{name}");
    Assert.NotNull(type);
    return Activator.CreateInstance(type, args)!;
  }
}
