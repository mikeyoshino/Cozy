namespace Cozy.Api.UnitTests.Features.Social;

using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Cozy.Api.Features.Identity;
using Cozy.Application.Common.Behaviors;
using Cozy.Application.Features.Chat;
using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Chat;
using Cozy.Contracts.Features.Chat.GetMessages;
using Cozy.Contracts.Features.Chat.ListConversations;
using Cozy.Contracts.Features.Identity.Authentication;
using Cozy.Domain.Features.Chat;
using Cozy.Domain.Features.Identity;
using Cozy.Domain.Features.Media;
using Cozy.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static ChatTestFixture;

public sealed class ChatHistoryTests
{
  [Fact]
  public async Task Latest_bootstrap_older_and_forward_pages_are_chronological_without_duplicates_or_read_mutation()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    for (var i = 1; i <= 7; i++)
      Success(await f.Send(i % 2 == 1 ? f.A : f.B, room.Id, Guid.NewGuid(), $"message {i}"));
    var latest = Success(await History(f, f.A, room.Id, limit: 3));
    Assert.Equal([5L, 6L, 7L], latest.Items.Select(m => m.Sequence));
    Assert.Equal(7L, latest.HighWaterSequence);
    Assert.False(latest.HasMoreAfter);
    Assert.NotNull(latest.OlderCursor);
    var older = Success(await History(f, f.A, room.Id, latest.OlderCursor, limit: 3));
    Assert.Equal([2L, 3L, 4L], older.Items.Select(m => m.Sequence));
    var oldest = Success(await History(f, f.A, room.Id, older.OlderCursor, limit: 3));
    Assert.Equal([1L], oldest.Items.Select(m => m.Sequence));
    Assert.Null(oldest.OlderCursor);
    var forward = Success(await History(f, f.A, room.Id, after: 0, limit: 3));
    Assert.Equal([1L, 2L, 3L], forward.Items.Select(m => m.Sequence));
    Assert.True(forward.HasMoreAfter);
    var tail = Success(await History(f, f.A, room.Id, after: 6));
    Assert.Equal(7L, Assert.Single(tail.Items).Sequence);
    Assert.False(tail.HasMoreAfter);
    var empty = Success(await History(f, f.A, room.Id, after: 7));
    Assert.Empty(empty.Items);
    Assert.False(empty.HasMoreAfter);
    await using var db = f.Database.Open();
    Assert.All(await db.ConversationMembers.ToArrayAsync(Ct), m => Assert.Equal(0L, m.ReadSequence));
    Assert.Equal(7, await db.ChatOutbox.CountAsync(Ct));
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task Strangers_pending_revoked_and_both_block_directions_cannot_read_or_expose_lists(bool actorBlocks)
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    Success(await f.Send(f.A, room.Id, Guid.NewGuid(), "private intro"));
    Assert.Equal(1900, (await History(f, f.Stranger, room.Id)).Error!.Code);
    Assert.Empty(Success(await List(f, f.Stranger, "incoming")).Items);
    Assert.Equal(1900, (await History(f, f.A, Guid.NewGuid())).Error!.Code);
    await using var db = f.Database.Open();
    var blocker = actorBlocks ? f.A.Id.Value : f.B.Id.Value;
    var blocked = actorBlocks ? f.B.Id.Value : f.A.Id.Value;
    await db.Database.ExecuteSqlInterpolatedAsync(
      $"INSERT INTO user_blocks (blocker_id, blocked_id) VALUES ({blocker}, {blocked})", Ct);
    Assert.Equal(1903, (await History(f, f.A, room.Id)).Error!.Code);
    Assert.Empty(Success(await List(f, f.A, "waiting")).Items);
    Assert.Empty(Success(await List(f, f.B, "incoming")).Items);
    await db.Database.ExecuteSqlRawAsync("DELETE FROM user_blocks", Ct);
    await db.Database.ExecuteSqlInterpolatedAsync(
      $"UPDATE conversation_members SET active = false WHERE conversation_id = {room.Id} AND user_id = {f.A.Id.Value}", Ct);
    Assert.Equal(1900, (await History(f, f.A, room.Id)).Error!.Code);
    Assert.Empty(Success(await List(f, f.A, "waiting")).Items);
  }

  [Fact]
  public async Task Sections_exclude_empty_rooms_and_use_actual_initiator_other_name_time_and_incoming_unread()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    Assert.Empty(Success(await List(f, f.A, "established")).Items);
    Assert.Empty(Success(await List(f, f.A, "waiting")).Items);
    Assert.Empty(Success(await History(f, f.A, room.Id)).Items);
    f.Database.Clock.Now = f.Database.Clock.Now.AddTicks(1234567);
    var intro = Success(await f.Send(f.B, room.Id, Guid.NewGuid(), string.Concat(Enumerable.Repeat("🎵", 161))));
    var incoming = Assert.Single(Success(await List(f, f.A, "incoming")).Items);
    Assert.Equal("Bob", incoming.Title);
    Assert.Equal(string.Concat(Enumerable.Repeat("🎵", 160)), Property<string>(incoming, "LastMessagePreview"));
    Assert.Equal(intro.SavedAt, Property<DateTimeOffset>(incoming, "LastMessageAt"));
    Assert.False(Property<bool>(incoming, "LastMessageIsOwn"));
    Assert.False(Property<bool>(incoming, "LastMessageHasAttachment"));
    Assert.Equal(1L, Property<long>(incoming, "UnreadCount"));
    Assert.Empty(Success(await List(f, f.A, "waiting")).Items);
    Assert.Equal("Alice", Assert.Single(Success(await List(f, f.B, "waiting")).Items).Title);
    Success(await f.Send(f.A, room.Id, Guid.NewGuid(), "reply"));
    Assert.Empty(Success(await List(f, f.A, "incoming")).Items);
    var accepted = Assert.Single(Success(await List(f, f.A, "established")).Items);
    Assert.True(Property<bool>(accepted, "LastMessageIsOwn"));
    Assert.Equal(1L, Property<long>(accepted, "UnreadCount"));
    Assert.Equal(1L, Property<long>(Assert.Single(Success(await List(f, f.B, "established")).Items), "UnreadCount"));
  }

  [Fact]
  public async Task List_keyset_uses_persisted_timestamp_then_canonical_UUID_not_unrelated_sequences()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var first = Success(await f.Start(f.A, f.B));
    Success(await f.Send(f.A, first.Id, Guid.NewGuid()));
    Success(await f.Send(f.B, first.Id, Guid.NewGuid()));
    Success(await f.Send(f.A, first.Id, Guid.NewGuid()));
    f.Database.Clock.Now = f.Database.Clock.Now.AddDays(1);
    var second = Success(await f.Start(f.A, f.Stranger));
    Success(await f.Send(f.A, second.Id, Guid.NewGuid()));
    Success(await f.Send(f.Stranger, second.Id, Guid.NewGuid()));
    var page = Success(await List(f, f.A, "established", limit: 1));
    Assert.Equal(second.Id, Assert.Single(page.Items).Id);
    Assert.NotNull(page.NextCursor);
    Assert.Equal(first.Id, Assert.Single(Success(await List(f, f.A, "established", page.NextCursor, 1)).Items).Id);
    await using var db = f.Database.Open();
    await db.Database.ExecuteSqlInterpolatedAsync(
      $"UPDATE chat_messages SET saved_at = {f.Database.Clock.Now}", Ct);
    var ordered = new[] { first.Id, second.Id }.OrderByDescending(id => id.ToString("N"), StringComparer.Ordinal).ToArray();
    page = Success(await List(f, f.A, "established", limit: 1));
    Assert.Equal(ordered[0], Assert.Single(page.Items).Id);
    var next = Success(await List(f, f.A, "established", page.NextCursor, 1));
    Assert.Equal(ordered[1], Assert.Single(next.Items).Id);
    Assert.Null(next.NextCursor);
  }

  [Fact]
  public async Task Protected_cursors_reject_tamper_foreign_actor_room_section_kind_and_rejoin_generation()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    Success(await f.Send(f.A, room.Id, Guid.NewGuid()));
    Success(await f.Send(f.B, room.Id, Guid.NewGuid()));
    var other = Success(await f.Start(f.A, f.Stranger));
    Success(await f.Send(f.A, other.Id, Guid.NewGuid()));
    Success(await f.Send(f.Stranger, other.Id, Guid.NewGuid()));
    var before = Success(await History(f, f.A, room.Id, limit: 1)).OlderCursor!;
    Assert.Equal(100, (await History(f, f.B, room.Id, before)).Error!.Code);
    Assert.Equal(100, (await History(f, f.A, other.Id, before)).Error!.Code);
    Assert.Equal(100, (await History(f, f.A, room.Id, "bad-" + before)).Error!.Code);
    var list = Success(await List(f, f.A, "established", limit: 1)).NextCursor!;
    Assert.Equal(100, (await List(f, f.B, "established", list)).Error!.Code);
    Assert.Equal(100, (await List(f, f.A, "incoming", list)).Error!.Code);
    Assert.Equal(100, (await History(f, f.A, room.Id, list)).Error!.Code);
    Assert.Equal(100, (await List(f, f.A, "established", before)).Error!.Code);
    await using var db = f.Database.Open();
    var member = await db.ConversationMembers.SingleAsync(m => m.ConversationId == room.Id && m.UserId == f.A.Id, Ct);
    member.Revoke();
    await db.SaveChangesAsync(Ct);
    Assert.Equal(1900, (await History(f, f.A, room.Id, before)).Error!.Code);
    member.Reactivate(2);
    await db.SaveChangesAsync(Ct);
    Assert.Equal(100, (await History(f, f.A, room.Id, before)).Error!.Code);
    Assert.Empty(Success(await History(f, f.A, room.Id)).Items);
    Success(await f.Send(f.B, room.Id, Guid.NewGuid(), "post join"));
    Assert.Equal([3L], Success(await History(f, f.A, room.Id, after: 0)).Items.Select(m => m.Sequence));
    var row = Assert.Single(Success(await List(f, f.A, "established")).Items, r => r.Id == room.Id);
    Assert.Equal(1L, Property<long>(row, "UnreadCount"));
    Assert.Equal(2L, row.OwnReadSequence);
  }

  [Fact]
  public async Task Invalid_windows_limits_and_cursor_shapes_are_validation_errors()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    foreach (var limit in new[] { -1, 0, 101 })
    {
      await Assert.ThrowsAsync<CozyValidationException>(() => History(f, f.A, room.Id, limit: limit));
      await Assert.ThrowsAsync<CozyValidationException>(() => List(f, f.A, "established", limit: limit));
    }
    await Assert.ThrowsAsync<CozyValidationException>(() => History(f, f.A, room.Id, after: -1));
    Assert.Equal(100, (await History(f, f.A, room.Id, after: 1)).Error!.Code);
    await Assert.ThrowsAsync<CozyValidationException>(() => History(f, f.A, room.Id, "anything", after: 0));
    await Assert.ThrowsAsync<CozyValidationException>(() => History(f, f.A, room.Id, new string('a', 1025)));
    await Assert.ThrowsAsync<CozyValidationException>(() => History(f, f.A, room.Id, ""));
    await Assert.ThrowsAsync<CozyValidationException>(() => List(f, f.A, "bogus"));
    await Assert.ThrowsAsync<CozyValidationException>(() => List(f, f.A, "established", ""));
  }

  [Fact]
  public async Task Concurrent_send_after_snapshot_never_returns_items_above_captured_highwater()
  {
    var race = new ReadRace();
    await using var f = await ChatTestFixture.CreateAsync(race);
    var room = Success(await f.Start(f.A, f.B));
    Success(await f.Send(f.A, room.Id, Guid.NewGuid()));
    Success(await f.Send(f.B, room.Id, Guid.NewGuid()));
    race.BeforeMessages = async () => Success(await f.Send(f.B, room.Id, Guid.NewGuid(), "concurrent"));
    var page = Success(await History(f, f.A, room.Id, after: 0));
    Assert.True(race.Triggered);
    Assert.Equal(2L, page.HighWaterSequence);
    Assert.Equal([1L, 2L], page.Items.Select(m => m.Sequence));
    Assert.False(page.HasMoreAfter);
    var caughtUp = Success(await History(f, f.A, room.Id, after: page.HighWaterSequence));
    Assert.Equal(3L, Assert.Single(caughtUp.Items).Sequence);
    Assert.Equal(3L, caughtUp.HighWaterSequence);
  }

  [Fact]
  public async Task Entitlement_rechecked_after_read_denies_concurrent_revocation()
  {
    var race = new ReadRace();
    await using var f = await ChatTestFixture.CreateAsync(race);
    var room = Success(await f.Start(f.A, f.B));
    Success(await f.Send(f.A, room.Id, Guid.NewGuid()));
    race.BeforeMessages = async () =>
    {
      await using var db = f.Database.Open();
      await db.Database.ExecuteSqlInterpolatedAsync(
        $"UPDATE conversation_members SET active = false, generation = generation + 1 WHERE conversation_id = {room.Id} AND user_id = {f.A.Id.Value}", Ct);
    };
    Assert.Equal(1900, (await History(f, f.A, room.Id)).Error!.Code);
    Assert.True(race.Triggered);
  }

  [Fact]
  public async Task Bounded_list_refilter_keeps_continuation_when_visible_page_empties_without_N_plus_one()
  {
    var race = new ReadRace();
    await using var f = await ChatTestFixture.CreateAsync(race);
    var first = Success(await f.Start(f.A, f.B));
    var second = Success(await f.Start(f.A, f.Stranger));
    Success(await f.Send(f.A, first.Id, Guid.NewGuid()));
    Success(await f.Send(f.B, first.Id, Guid.NewGuid()));
    f.Database.Clock.Now = f.Database.Clock.Now.AddDays(1);
    Success(await f.Send(f.A, second.Id, Guid.NewGuid()));
    Success(await f.Send(f.Stranger, second.Id, Guid.NewGuid()));
    race.AfterList = async () =>
    {
      await using var db = f.Database.Open();
      await db.Database.ExecuteSqlInterpolatedAsync(
        $"UPDATE conversation_members SET active = false, generation = generation + 1 WHERE conversation_id = {second.Id} AND user_id = {f.A.Id.Value}", Ct);
    };
    race.Commands.Clear();
    var page = Success(await List(f, f.A, "established", limit: 1));
    Assert.True(race.Triggered);
    Assert.Empty(page.Items);
    Assert.NotNull(page.NextCursor);
    Assert.Equal(first.Id, Assert.Single(Success(await List(f, f.A, "established", page.NextCursor, 1)).Items).Id);
    Assert.DoesNotContain(race.Commands, sql => sql.Contains("pg_advisory", StringComparison.OrdinalIgnoreCase));
    Assert.InRange(race.Commands.Count, 2, 6);
    Assert.Contains(race.Commands, sql => sql.Contains("LIMIT", StringComparison.OrdinalIgnoreCase));
  }

  [Fact]
  public async Task Party_active_join_boundary_is_entitlement_with_persisted_title_and_no_prejoin_preview()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    await using var db = f.Database.Open();
    var id = Guid.NewGuid();
    var party = Cozy.Domain.Features.Parties.Party.Create(f.B.Id, "Actual party", null, "Bangkok",
      f.Database.Clock.Now.AddDays(1), f.Database.Clock.Now.AddDays(2), "Asia/Bangkok", 100, 20, null);
    db.Parties.Add(party);
    await db.SaveChangesAsync(Ct);
    await db.Database.ExecuteSqlInterpolatedAsync(
      $"INSERT INTO conversations (id, kind, party_id, consent, last_sequence, version) VALUES ({id}, 1, {party.Id}, 0, 2, 2)", Ct);
    db.ConversationMembers.Add(ConversationMember.Join(id, f.A.Id, 1));
    db.ChatMessages.Add(ChatMessage.Saved(id, f.B.Id, Guid.NewGuid(), 1, f.Database.Clock.Now, "private prejoin", null, new string('a', 64)));
    db.ChatMessages.Add(ChatMessage.Saved(id, f.B.Id, Guid.NewGuid(), 2, f.Database.Clock.Now, "accessible", null, new string('b', 64)));
    await db.SaveChangesAsync(Ct);
    var row = Assert.Single(Success(await List(f, f.A, "established")).Items);
    Assert.Equal("Party", row.Kind);
    Assert.Equal("Actual party", row.Title);
    Assert.Equal("accessible", Property<string>(row, "LastMessagePreview"));
    Assert.Equal(1L, Property<long>(row, "UnreadCount"));
    Assert.Equal([2L], Success(await History(f, f.A, id)).Items.Select(m => m.Sequence));
    Assert.Equal(1900, (await History(f, f.Stranger, id)).Error!.Code);
  }

  [Fact]
  public async Task Long_sequences_and_backward_compatible_metadata_serialize_without_precision_loss()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    Success(await f.Send(f.A, room.Id, Guid.NewGuid()));
    Success(await f.Send(f.B, room.Id, Guid.NewGuid()));
    await using var db = f.Database.Open();
    const long sequence = 9007199254740993;
    await db.Database.ExecuteSqlInterpolatedAsync(
      $"UPDATE conversations SET last_sequence = {sequence} WHERE id = {room.Id}", Ct);
    await db.Database.ExecuteSqlInterpolatedAsync(
      $"UPDATE chat_messages SET sequence = {sequence} WHERE conversation_id = {room.Id} AND sequence = 2", Ct);
    var row = Assert.Single(Success(await List(f, f.A, "established")).Items);
    var json = JsonSerializer.SerializeToElement(row, new JsonSerializerOptions(JsonSerializerDefaults.Web));
    Assert.Equal(sequence, json.GetProperty("lastSequence").GetInt64());
    Assert.Equal(1L, json.GetProperty("unreadCount").GetInt64());
    Assert.Equal(f.Database.Clock.Now, json.GetProperty("lastMessageAt").GetDateTimeOffset());
    var history = Success(await History(f, f.A, room.Id, after: 1));
    Assert.Equal(sequence, Assert.Single(history.Items).Sequence);
    Assert.Equal(sequence, history.HighWaterSequence);
    Assert.False(history.HasMoreAfter);
    var oldShape = JsonSerializer.Deserialize<ConversationDto>(
      $$"""{"Id":"{{room.Id}}","Kind":"Direct","State":"Accepted","Title":"Bob","LastSequence":2,"OwnReadSequence":0,"Version":2}""")!;
    Assert.Equal(0L, Property<long>(oldShape, "UnreadCount"));
    Assert.Null(typeof(ConversationDto).GetProperty("LastMessageAt")!.GetValue(oldShape));
    Assert.Equal(new ConversationDto(room.Id, "Direct", "Accepted", "Bob", 2, 0, 2), oldShape);
  }

  [Fact]
  public async Task Attachment_only_list_preview_is_null_for_client_localization_and_no_private_media_content_is_exposed()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    Success(await f.Send(f.A, room.Id, Guid.NewGuid()));
    Success(await f.Send(f.B, room.Id, Guid.NewGuid()));
    await using var db = f.Database.Open();
    var media = MediaAsset.Create(f.B.Id.Value, "image/png", 100, f.Database.Clock.Now, MediaPurpose.PrivateChat, room.Id);
    media.Complete(100, new string('a', 64), f.Database.Clock.Now);
    Assert.True(media.Finish(media.Claim(f.Database.Clock.Now)!.Value, null));
    var attachment = ChatAttachment.Create(room.Id, f.B.Id, media.Id);
    attachment.MarkReady();
    db.AddRange(media, attachment);
    await db.SaveChangesAsync(Ct);
    var sent = Success(await f.Send(f.B, room.Id, Guid.NewGuid(), null, attachment.Id));
    var row = Assert.Single(Success(await List(f, f.A, "established")).Items);
    Assert.Null(row.LastMessagePreview);
    Assert.Equal(sent.SavedAt, row.LastMessageAt);
    Assert.True(row.LastMessageHasAttachment);
    Assert.False(row.LastMessageIsOwn);
    Assert.Equal(2L, row.UnreadCount);
    var history = Success(await History(f, f.A, room.Id, after: 2));
    Assert.Equal(attachment.Id, Assert.Single(history.Items).AttachmentId);
    foreach (var payload in new object[] { row, history })
    {
      var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions(JsonSerializerDefaults.Web));
      Assert.DoesNotContain(media.Id.ToString(), json);
      Assert.DoesNotContain("url", json, StringComparison.OrdinalIgnoreCase);
      Assert.DoesNotContain("bytes", json, StringComparison.OrdinalIgnoreCase);
      Assert.DoesNotContain("image/png", json);
      Assert.DoesNotContain(new string('a', 64), json);
    }
  }

  [Fact]
  public async Task Immutable_reads_ignore_pretracked_stale_highwater_and_membership_without_locks_or_tracking()
  {
    var observer = new ReadRace();
    await using var f = await ChatTestFixture.CreateAsync(observer);
    var room = Success(await f.Start(f.A, f.B));
    using var provider = f.Provider(f.A);
    using var scope = provider.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<CozyDbContext>();
    var staleRoom = await db.Conversations.SingleAsync(Ct);
    var staleMember = await db.ConversationMembers.SingleAsync(m => m.UserId == f.A.Id, Ct);
    Success(await f.Send(f.A, room.Id, Guid.NewGuid()));
    Success(await f.Send(f.B, room.Id, Guid.NewGuid()));
    observer.Commands.Clear();
    var page = Success(await Dispatch<MessagePage>(scope.ServiceProvider, new GetMessagesQuery(room.Id)));
    Assert.Equal(2L, page.HighWaterSequence);
    Assert.Equal(2, page.Items.Length);
    Assert.Equal(0L, staleRoom.LastSequence);
    Assert.True(staleMember.Active);
    Assert.Equal(2, db.ChangeTracker.Entries().Count());
    Assert.DoesNotContain(observer.Commands, sql => sql.Contains("pg_advisory", StringComparison.OrdinalIgnoreCase));
    Assert.All(observer.Commands, sql => Assert.StartsWith("SELECT", sql.TrimStart(), StringComparison.OrdinalIgnoreCase));
    await using var mutation = f.Database.Open();
    await mutation.Database.ExecuteSqlInterpolatedAsync(
      $"UPDATE conversation_members SET active = false, generation = generation + 1 WHERE conversation_id = {room.Id} AND user_id = {f.A.Id.Value}", Ct);
    Assert.Equal(1900, (await Dispatch<MessagePage>(scope.ServiceProvider, new GetMessagesQuery(room.Id))).Error!.Code);
    Assert.Empty(Success(await Dispatch<ConversationPage>(scope.ServiceProvider, new ListConversationsQuery())).Items);
    Assert.True(staleMember.Active);
  }

  [Fact]
  public async Task Protected_invalid_sequence_types_and_timestamp_boundaries_fail_explicitly()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    Success(await f.Send(f.A, room.Id, Guid.NewGuid()));
    using var provider = f.Provider(f.A);
    var protection = provider.GetRequiredService<IDataProtectionProvider>();
    var older = protection.CreateProtector("social.chat.history.older.v1");
    foreach (var boundary in new[] { "-1", "0", "2", "+1", "1.0", "9223372036854775808", "1|extra" })
    {
      var cursor = older.Protect($"{f.A.Id.Value:N}|{room.Id:N}|1|{boundary}");
      Assert.Equal(100, (await History(f, f.A, room.Id, cursor)).Error!.Code);
    }
    var list = protection.CreateProtector("social.chat.conversations.v1");
    foreach (var ticks in new[] { "-1", "3155378976000000000", "1", "+10", "1.5" })
    {
      var cursor = list.Protect($"{f.A.Id.Value:N}|waiting|{ticks}|{room.Id:N}");
      Assert.Equal(100, (await List(f, f.A, "waiting", cursor)).Error!.Code);
    }
    using var scope = provider.CreateScope();
    var cursors = scope.ServiceProvider.GetRequiredService<IChatCursor>();
    Assert.Throws<ArgumentException>(() => cursors.ProtectOlder(Guid.Empty, room.Id, 1, 1));
    Assert.Throws<ArgumentException>(() => cursors.ProtectList(f.A.Id.Value, "waiting",
      new(f.Database.Clock.Now.AddTicks(1), room.Id)));
  }

  [Fact]
  public async Task Many_party_rooms_use_two_bounded_reads_and_no_prejoin_or_pending_membership_leaks()
  {
    var observer = new ReadRace();
    await using var f = await ChatTestFixture.CreateAsync(observer);
    await using var db = f.Database.Open();
    Guid inactiveRoom = default;
    for (var i = 0; i < 25; i++)
    {
      var id = Guid.NewGuid();
      var party = Cozy.Domain.Features.Parties.Party.Create(f.B.Id, "Actual party", null, "Bangkok",
        f.Database.Clock.Now.AddDays(1), f.Database.Clock.Now.AddDays(2), "Asia/Bangkok", 100, 20, null);
      db.Parties.Add(party);
      await db.SaveChangesAsync(Ct);
      await db.Database.ExecuteSqlInterpolatedAsync(
        $"INSERT INTO conversations (id, kind, party_id, consent, last_sequence, version) VALUES ({id}, 1, {party.Id}, 0, 1, 1)", Ct);
      var member = ConversationMember.Join(id, f.A.Id, i == 23 ? 1 : 0);
      if (i == 24)
      {
        member.Revoke();
        inactiveRoom = id;
      }
      db.ConversationMembers.Add(member);
      db.ChatMessages.Add(ChatMessage.Saved(id, f.B.Id, Guid.NewGuid(), 1, f.Database.Clock.Now.AddMinutes(i), $"row {i}", null, new string('a', 64)));
    }
    await db.SaveChangesAsync(Ct);
    observer.Commands.Clear();
    var page = Success(await List(f, f.A, "established", limit: 5));
    Assert.Equal(5, page.Items.Length);
    Assert.Equal(["row 22", "row 21", "row 20", "row 19", "row 18"], page.Items.Select(row => row.LastMessagePreview));
    Assert.NotNull(page.NextCursor);
    Assert.Equal(2, observer.Commands.Count);
    Assert.Contains(observer.Commands, sql => sql.Contains("MATERIALIZED", StringComparison.OrdinalIgnoreCase));
    Assert.All(page.Items, row => { Assert.Equal(1L, row.UnreadCount); Assert.Equal("Actual party", row.Title); });
    Assert.Empty(Success(await List(f, f.A, "incoming")).Items);
    Assert.Empty(Success(await List(f, f.A, "waiting")).Items);
    Assert.Equal(1900, (await History(f, f.A, inactiveRoom)).Error!.Code);
    await db.Database.ExecuteSqlInterpolatedAsync(
      $"UPDATE conversation_members SET generation = 1 WHERE conversation_id = {inactiveRoom} AND user_id = {f.A.Id.Value}", Ct);
    Assert.Equal(1900, (await History(f, f.A, inactiveRoom)).Error!.Code);
  }

  [Fact]
  public async Task Real_HTTP_lists_history_auth_validation_and_route_actor_overrides_obey_envelope()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    using var host = new WebApplicationFactory<IdentityController>().WithWebHostBuilder(builder =>
    {
      builder.UseEnvironment("Production");
      builder.UseSetting("ConnectionStrings:Cozy", f.Database.ConnectionString);
      builder.UseSetting("Jwt:Key", "cozy-chat-history-test-key-at-least-thirty-two-bytes-long");
      builder.UseSetting("Jwt:Issuer", "cozy-chat-test");
      builder.UseSetting("Jwt:Audience", "cozy");
      builder.ConfigureServices(services => services.AddSingleton<TimeProvider>(f.Database.Clock));
    });
    using var client = host.CreateClient();
    using var anonymous = await client.GetAsync("api/v1/chat/conversations", Ct);
    Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
    using var login = await client.PostAsJsonAsync(RegisterEmailCommand.RouteTemplate,
      new RegisterEmailCommand("chat-history-http@example.com", "long password??"), Ct);
    var session = (await login.Content.ReadFromJsonAsync<ApiResponse<AuthSessionResponse>>(Ct))!.Data!;
    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
    using var opened = await client.PostAsJsonAsync("api/v1/chat/direct", new { recipientId = f.B.Id.Value }, Ct);
    var room = (await opened.Content.ReadFromJsonAsync<ApiResponse<ConversationDto>>(Ct))!.Data!;
    Success(await f.Send(f.B, room.Id, Guid.NewGuid(), "private intro"));
    using var list = await client.GetAsync($"api/v1/chat/conversations?section=incoming&actorId={f.Stranger.Id.Value}&userId={f.Stranger.Id.Value}", Ct);
    Assert.Equal(HttpStatusCode.OK, list.StatusCode);
    Assert.Equal(room.Id, Assert.Single((await list.Content.ReadFromJsonAsync<ApiResponse<ConversationPage>>(Ct))!.Data!.Items).Id);
    using var history = await client.GetAsync($"api/v1/chat/conversations/{room.Id}/messages?actorId={f.Stranger.Id.Value}", Ct);
    Assert.Equal(HttpStatusCode.OK, history.StatusCode);
    Assert.Equal(room.Id, Assert.Single((await history.Content.ReadFromJsonAsync<ApiResponse<MessagePage>>(Ct))!.Data!.Items).ConversationId);
    foreach (var query in new[]
      {
        "limit=-1", "before=bad&afterSequence=0", $"conversationId={Guid.NewGuid()}", "afterSequence=-1",
        "before=", "before=%20%20", "before=%09", "before=&afterSequence=0"
      })
    {
      using var invalid = await client.GetAsync($"api/v1/chat/conversations/{room.Id}/messages?{query}", Ct);
      Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
      var error = (await invalid.Content.ReadFromJsonAsync<ApiResponse<MessagePage>>(Ct))!;
      Assert.False(error.Success);
      Assert.Null(error.Data);
      Assert.DoesNotContain("private intro", await invalid.Content.ReadAsStringAsync(Ct));
    }
    foreach (var query in new[] { "cursor=", "cursor=%20%20", "cursor=%09" })
    {
      using var invalid = await client.GetAsync($"api/v1/chat/conversations?section=incoming&{query}", Ct);
      Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
      var error = (await invalid.Content.ReadFromJsonAsync<ApiResponse<ConversationPage>>(Ct))!;
      Assert.False(error.Success);
      Assert.Equal(100, error.Code);
      Assert.Null(error.Data);
      Assert.DoesNotContain("private intro", await invalid.Content.ReadAsStringAsync(Ct));
    }
    using var reply = await client.PostAsJsonAsync($"api/v1/chat/conversations/{room.Id}/messages",
      new { clientMessageId = Guid.NewGuid(), text = "reply" }, Ct);
    Assert.Equal(HttpStatusCode.OK, reply.StatusCode);
    Success(await f.Send(f.B, room.Id, Guid.NewGuid(), "tail"));
    using var latest = await client.GetAsync(new GetMessagesQuery(room.Id, Limit: 1).Path, Ct);
    Assert.Equal(HttpStatusCode.OK, latest.StatusCode);
    var page = (await latest.Content.ReadFromJsonAsync<ApiResponse<MessagePage>>(Ct))!.Data!;
    Assert.Equal(3L, Assert.Single(page.Items).Sequence);
    Assert.NotNull(page.OlderCursor);
    using var conflicting = await client.GetAsync(new GetMessagesQuery(room.Id, page.OlderCursor, 2, 1).Path, Ct);
    Assert.Equal(HttpStatusCode.BadRequest, conflicting.StatusCode);
    using var older = await client.GetAsync(new GetMessagesQuery(room.Id, page.OlderCursor, Limit: 1).Path, Ct);
    Assert.Equal(2L, Assert.Single((await older.Content.ReadFromJsonAsync<ApiResponse<MessagePage>>(Ct))!.Data!.Items).Sequence);
    using var catchup = await client.GetAsync(new GetMessagesQuery(room.Id, AfterSequence: 2, Limit: 1).Path, Ct);
    Assert.Equal(3L, Assert.Single((await catchup.Content.ReadFromJsonAsync<ApiResponse<MessagePage>>(Ct))!.Data!.Items).Sequence);
    using var incomingAfterReply = await client.GetAsync(new ListConversationsQuery(Section: "incoming", Limit: 1).Path, Ct);
    Assert.Empty((await incomingAfterReply.Content.ReadFromJsonAsync<ApiResponse<ConversationPage>>(Ct))!.Data!.Items);
    using var established = await client.GetAsync(new ListConversationsQuery(Section: "established", Limit: 1).Path, Ct);
    Assert.Equal(room.Id, Assert.Single((await established.Content.ReadFromJsonAsync<ApiResponse<ConversationPage>>(Ct))!.Data!.Items).Id);
    using var openedSecond = await client.PostAsJsonAsync("api/v1/chat/direct", new { recipientId = f.Stranger.Id.Value }, Ct);
    var second = (await openedSecond.Content.ReadFromJsonAsync<ApiResponse<ConversationDto>>(Ct))!.Data!;
    f.Database.Clock.Now = f.Database.Clock.Now.AddMinutes(1);
    Success(await f.Send(f.Stranger, second.Id, Guid.NewGuid(), "second intro"));
    using var secondReply = await client.PostAsJsonAsync($"api/v1/chat/conversations/{second.Id}/messages",
      new { clientMessageId = Guid.NewGuid(), text = "second reply" }, Ct);
    Assert.Equal(HttpStatusCode.OK, secondReply.StatusCode);
    using var firstListPage = await client.GetAsync(new ListConversationsQuery(Limit: 1).Path, Ct);
    var rooms = (await firstListPage.Content.ReadFromJsonAsync<ApiResponse<ConversationPage>>(Ct))!.Data!;
    Assert.Equal(second.Id, Assert.Single(rooms.Items).Id);
    Assert.NotNull(rooms.NextCursor);
    using var nextListPage = await client.GetAsync(new ListConversationsQuery(rooms.NextCursor, 1).Path, Ct);
    var nextRooms = (await nextListPage.Content.ReadFromJsonAsync<ApiResponse<ConversationPage>>(Ct))!.Data!;
    Assert.Equal(room.Id, Assert.Single(nextRooms.Items).Id);
    Assert.Null(nextRooms.NextCursor);
  }

  private static async Task<Result<MessagePage>> History(ChatTestFixture f, User actor, Guid room,
    string? before = null, long? after = null, int limit = 50)
  {
    using var provider = f.Provider(actor);
    using var scope = provider.CreateScope();
    return await Dispatch<MessagePage>(scope.ServiceProvider, new GetMessagesQuery(room, before, after, limit));
  }

  private static async Task<Result<ConversationPage>> List(ChatTestFixture f, User actor, string section,
    string? cursor = null, int limit = 30)
  {
    using var provider = f.Provider(actor);
    using var scope = provider.CreateScope();
    return await Dispatch<ConversationPage>(scope.ServiceProvider, new ListConversationsQuery(cursor, limit, section));
  }

  private static T Property<T>(ConversationDto row, string name) =>
    Assert.IsType<T>(typeof(ConversationDto).GetProperty(name)?.GetValue(row));

  private sealed class ReadRace : DbCommandInterceptor
  {
    public Func<Task>? BeforeMessages { get; set; }
    public Func<Task>? AfterList { get; set; }
    public bool Triggered { get; private set; }
    public List<string> Commands { get; } = [];
    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
      DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
      Commands.Add(command.CommandText);
      if (BeforeMessages is { } callback && command.CommandText.Contains("FROM chat_messages", StringComparison.OrdinalIgnoreCase))
      {
        BeforeMessages = null;
        Triggered = true;
        await callback();
      }
      return result;
    }
    public override async ValueTask<DbDataReader> ReaderExecutedAsync(
      DbCommand command, CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken = default)
    {
      if (AfterList is { } callback && command.CommandText.Contains("LATERAL", StringComparison.OrdinalIgnoreCase))
      {
        AfterList = null;
        Triggered = true;
        await callback();
      }
      return result;
    }
  }
}
