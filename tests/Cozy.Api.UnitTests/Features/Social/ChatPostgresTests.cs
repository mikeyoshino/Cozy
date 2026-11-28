namespace Cozy.Api.UnitTests.Features.Social;

using System.Data.Common;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cozy.Api.Features.Identity;
using Cozy.Application.Abstractions;
using Cozy.Application.Features.Chat;
using Cozy.Contracts.Features.Identity.Authentication;
using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Chat;
using Cozy.Domain.Features.Chat;
using Cozy.Domain.Features.Identity;
using Cozy.Domain.Features.Media;
using Cozy.Infrastructure.Features.Chat;
using Cozy.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;
using Xunit;
using static ChatTestFixture;

public sealed class ChatPostgresTests
{
  [Fact]
  public async Task Reversed_direct_pair_race_creates_one_empty_room_with_two_members()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var rooms = await Task.WhenAll(Enumerable.Range(0, 12).Select(i => i % 2 == 0 ? f.Start(f.A, f.B) : f.Start(f.B, f.A)));
    var id = Success(rooms[0]).Id;
    Assert.All(rooms, result => { Assert.Equal(id, Success(result).Id); Assert.Equal("Empty", result.Value!.State); });
    Assert.Equal("Bob", rooms[0].Value!.Title);
    Assert.Equal("Alice", rooms[1].Value!.Title);
    await using var db = f.Database.Open();
    Assert.Equal(1, await Count(db, "conversations"));
    Assert.Equal(2, await Count(db, "conversation_members"));
    Assert.Equal(0, await Count(db, "chat_messages"));
  }

  [Fact]
  public async Task Recipient_first_text_is_initiator_and_multi_device_intro_commits_once()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => f.Send(f.B, room.Id, Guid.NewGuid())));
    Assert.Single(results, result => result.IsSuccess);
    Assert.All(results.Where(result => !result.IsSuccess), result => Assert.Equal(1901, result.Error!.Code));
    Assert.Equal("Waiting", Success(await f.Start(f.A, f.B)).State);
    Assert.Equal(2L, Success(await f.Send(f.A, room.Id, Guid.NewGuid(), "reply")).Sequence);
    Assert.Equal("Accepted", Success(await f.Start(f.B, f.A)).State);
    await using var db = f.Database.Open();
    Assert.Equal(2, await Count(db, "chat_outbox"));
    Assert.Equal(2, await Count(db, "chat_messages"));
    Assert.Equal(3L, await Quota(db));
  }

  [Fact]
  public async Task Opposing_first_texts_serialize_into_intro_and_acceptance()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    var results = await Task.WhenAll(f.Send(f.A, room.Id, Guid.NewGuid()), f.Send(f.B, room.Id, Guid.NewGuid()));
    Assert.Equal([1L, 2L], results.Select(result => Success(result).Sequence).Order().ToArray());
    Assert.Equal("Accepted", Success(await f.Start(f.A, f.B)).State);
  }

  [Fact]
  public async Task Idempotent_retry_is_same_saved_message_and_conflicts_across_payload_or_rooms()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    var nonce = Guid.NewGuid();
    var first = Success(await f.Send(f.A, room.Id, nonce, "  hello  "));
    var retries = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => f.Send(f.A, room.Id, nonce, "hello")));
    Assert.All(retries, retry => Assert.Equal(first, Success(retry)));
    Assert.Equal(1904, (await f.Send(f.A, room.Id, nonce, "different")).Error!.Code);
    var other = Success(await f.Start(f.A, f.Stranger));
    Assert.Equal(1904, (await f.Send(f.A, other.Id, nonce)).Error!.Code);
    await using var db = f.Database.Open();
    Assert.Equal(1, await Count(db, "chat_messages"));
    Assert.Equal(1, await Count(db, "chat_outbox"));
    Assert.Equal(2L, await Quota(db));
  }

  [Fact]
  public async Task Sub_microsecond_clock_returns_exact_saved_ack_on_replay_with_consistent_outbox_timestamps()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    f.Database.Clock.Now = new DateTimeOffset(2026, 11, 27, 12, 0, 0, TimeSpan.Zero).AddTicks(1234567);
    var room = Success(await f.Start(f.A, f.B));
    var nonce = Guid.NewGuid();
    var first = Success(await f.Send(f.A, room.Id, nonce));
    var replay = Success(await f.Send(f.A, room.Id, nonce));
    Assert.Equal(first, replay);
    Assert.Equal(f.Database.Clock.Now.AddTicks(-7), first.SavedAt);
    Assert.Equal(0L, first.SavedAt.Ticks % TimeSpan.TicksPerMicrosecond);
    await using var db = f.Database.Open();
    var persisted = await db.ChatMessages.SingleAsync(Ct);
    var outbox = await db.ChatOutbox.SingleAsync(Ct);
    Assert.Equal(first.SavedAt, persisted.SavedAt);
    Assert.Equal(first.SavedAt, outbox.CreatedAt);
    Assert.Equal(first.SavedAt, outbox.NextAttemptAt);
    Assert.Equal(first.Id, outbox.MessageId);
    Assert.Equal(1L, (await db.Conversations.SingleAsync(Ct)).LastSequence);
    Assert.Equal(2L, await Quota(db));
  }

  [Fact]
  public async Task Wrong_actor_and_both_block_directions_cannot_send_or_replay()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    var nonce = Guid.NewGuid();
    Success(await f.Send(f.A, room.Id, nonce));
    Assert.Equal(1900, (await f.Send(f.Stranger, room.Id, Guid.NewGuid())).Error!.Code);
    await using var db = f.Database.Open();
    await db.Database.ExecuteSqlInterpolatedAsync(
      $"INSERT INTO user_blocks (blocker_id, blocked_id) VALUES ({f.B.Id.Value}, {f.A.Id.Value})", Ct);
    Assert.Equal(1903, (await f.Send(f.A, room.Id, nonce)).Error!.Code);
    Assert.Equal(1903, (await f.Start(f.A, f.B)).Error!.Code);
    await db.Database.ExecuteSqlRawAsync("DELETE FROM user_blocks", Ct);
    await db.Database.ExecuteSqlInterpolatedAsync(
      $"INSERT INTO user_blocks (blocker_id, blocked_id) VALUES ({f.A.Id.Value}, {f.B.Id.Value})", Ct);
    Assert.Equal(1903, (await f.Send(f.B, room.Id, Guid.NewGuid())).Error!.Code);
    Assert.Equal(1, await Count(db, "chat_messages"));
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task Staging_and_before_commit_failures_roll_back_sequence_consent_message_outbox_and_quota(bool beforeCommit)
  {
    var failure = new CommitFailure();
    var staging = new StagingFailure();
    await using var f = await ChatTestFixture.CreateAsync(beforeCommit ? failure : staging);
    var room = Success(await f.Start(f.A, f.B));
    var nonce = Guid.NewGuid();
    failure.Armed = beforeCommit;
    staging.Armed = !beforeCommit;
    await Assert.ThrowsAsync<InvalidOperationException>(() => f.Send(f.A, room.Id, nonce));
    failure.Armed = staging.Armed = false;
    Assert.Equal("Empty", Success(await f.Start(f.A, f.B)).State);
    await using var db = f.Database.Open();
    Assert.Equal(0, await Count(db, "chat_messages"));
    Assert.Equal(0, await Count(db, "chat_outbox"));
    Assert.Equal(0L, await Quota(db));
    Assert.Equal(1L, Success(await f.Send(f.B, room.Id, nonce)).Sequence);
  }

  [Fact]
  public async Task Saved_outbox_propagates_only_valid_current_W3C_context_without_private_payload()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    using var activity = new Activity("test.chat").SetIdFormat(ActivityIdFormat.W3C).Start();
    activity.AddBaggage("secret", "private");
    Success(await f.Send(f.A, room.Id, Guid.NewGuid(), "not in outbox"));
    await using var db = f.Database.Open();
    var trace = await db.Database.SqlQueryRaw<string>("SELECT trace_parent AS \"Value\" FROM chat_outbox").SingleAsync(Ct);
    Assert.Equal(activity.Id, trace);
    Assert.Equal(55, trace.Length);
  }

  [Fact]
  public async Task Pretracked_stale_room_is_reloaded_after_lock_instead_of_overwriting_committed_reply()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    using var provider = f.Provider(f.A);
    using var scope = provider.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<CozyDbContext>();
    var stale = await db.Conversations.SingleAsync(Ct);
    Assert.Equal(DirectConsent.Empty, stale.Consent);
    Success(await f.Send(f.B, room.Id, Guid.NewGuid()));
    var reply = Success(await Dispatch<MessageDto>(scope.ServiceProvider, Message(room.Id, Guid.NewGuid(), "reply")));
    Assert.Equal(2L, reply.Sequence);
    Assert.Equal(EntityState.Detached, db.Entry(stale).State);
    Assert.Equal("Accepted", Success(await f.Start(f.A, f.B)).State);
  }

  [Fact]
  public async Task Transient_before_commit_failure_retries_from_fresh_locked_state_without_double_charging()
  {
    var failure = new RetryFailure();
    await using var f = await ChatTestFixture.CreateAsync(failure);
    var room = Success(await f.Start(f.A, f.B));
    failure.Armed = true;
    var nonce = Guid.NewGuid();
    var message = Success(await f.Send(f.A, room.Id, nonce));
    Assert.Equal(2, failure.Attempts);
    Assert.Equal(1L, message.Sequence);
    Assert.Equal(message, Success(await f.Send(f.A, room.Id, nonce)));
    await using var db = f.Database.Open();
    Assert.Equal(1, await db.ChatMessages.CountAsync(Ct));
    Assert.Equal(1, await db.ChatOutbox.CountAsync(Ct));
    Assert.Equal(2L, await Quota(db));
  }

  [Fact]
  public async Task Send_quota_is_shared_across_rooms_and_devices_and_idempotent_replay_is_not_charged()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var first = Success(await f.Start(f.A, f.B));
    var second = Success(await f.Start(f.A, f.Stranger));
    Success(await f.Send(f.B, first.Id, Guid.NewGuid()));
    Success(await f.Send(f.Stranger, second.Id, Guid.NewGuid()));
    async Task<Result<MessageDto>> Limited(Guid room, Guid nonce)
    {
      using var provider = f.Provider(f.A, services => services.Configure<SocialWriteQuotaOptions>(options => options.SendLimit = 1));
      using var scope = provider.CreateScope();
      return await Dispatch<MessageDto>(scope.ServiceProvider, Message(room, nonce));
    }
    var a = Guid.NewGuid();
    var b = Guid.NewGuid();
    var attempts = await Task.WhenAll(Limited(first.Id, a), Limited(second.Id, b));
    var saved = Success(Assert.Single(attempts, result => result.IsSuccess));
    var denied = Assert.Single(attempts, result => !result.IsSuccess);
    Assert.Equal(105, denied.Error!.Code);
    Assert.Equal(10L, denied.Error.RetryAfterSeconds);
    Assert.Equal(saved, Success(await Limited(saved.ConversationId, saved.ClientMessageId)));
    f.Database.Clock.Now = f.Database.Clock.Now.AddSeconds(10);
    Success(await Limited(saved.ConversationId == first.Id ? second.Id : first.Id, Guid.NewGuid()));
    await using var db = f.Database.Open();
    Assert.Equal(4, await db.ChatMessages.CountAsync(Ct));
  }

  [Fact]
  public async Task Self_pair_and_missing_recipient_never_create_members_or_room()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    Assert.Equal(100, (await f.Start(f.A, f.A)).Error!.Code);
    var absent = User.RegisterEmail("absent@example.com", "unused-hash", "Absent");
    Assert.False((await f.Start(f.A, absent)).IsSuccess);
    await using var db = f.Database.Open();
    Assert.Equal(0, await db.Conversations.CountAsync(Ct));
    Assert.Equal(0, await db.ConversationMembers.CountAsync(Ct));
  }

  [Fact]
  public async Task Ready_metadata_cannot_bypass_pending_or_foreign_media_or_absent_attachment_checks()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    Success(await f.Send(f.A, room.Id, Guid.NewGuid()));
    Success(await f.Send(f.B, room.Id, Guid.NewGuid()));
    await using var db = f.Database.Open();
    var pending = MediaAsset.Create(f.A.Id.Value, "image/png", 100, f.Database.Clock.Now);
    var foreign = MediaAsset.Create(f.B.Id.Value, "image/png", 100, f.Database.Clock.Now);
    foreign.Complete(100, new string('b', 64), f.Database.Clock.Now);
    Assert.True(foreign.Finish(foreign.Claim(f.Database.Clock.Now)!.Value, null));
    var pendingMetadata = ChatAttachment.Create(room.Id, f.A.Id, pending.Id);
    var foreignMetadata = ChatAttachment.Create(room.Id, f.A.Id, foreign.Id);
    pendingMetadata.MarkReady();
    foreignMetadata.MarkReady();
    db.AddRange(pending, foreign, pendingMetadata, foreignMetadata);
    await db.SaveChangesAsync(Ct);
    foreach (var id in new[] { pendingMetadata.Id, foreignMetadata.Id, Guid.NewGuid() })
      Assert.Equal(1905, (await f.Send(f.A, room.Id, Guid.NewGuid(), null, id)).Error!.Code);
    Assert.Equal(2, await db.ChatMessages.CountAsync(Ct));
    Assert.Equal(2L, (await db.Conversations.SingleAsync(Ct)).LastSequence);
    Assert.Equal(3L, await Quota(db));
  }

  [Fact]
  public async Task Shared_attachment_permission_is_denied_before_consent_and_all_permissions_deny_revoked_or_blocked_actors()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var opened = Success(await f.Start(f.A, f.B));
    using var provider = f.Provider(f.A);
    using var scope = provider.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<CozyDbContext>();
    var access = scope.ServiceProvider.GetRequiredService<IConversationAccess>();
    var room = await db.Conversations.AsNoTracking().SingleAsync(Ct);
    var beforeConsent = await access.CheckAsync(room, f.A.Id, ConversationPermission.Attachment, Ct);
    Assert.NotNull(beforeConsent);
    Assert.Equal(1902, beforeConsent.Code);
    Assert.Null(await access.CheckAsync(room, f.A.Id, ConversationPermission.History, Ct));
    Success(await f.Send(f.A, opened.Id, Guid.NewGuid()));
    Success(await f.Send(f.B, opened.Id, Guid.NewGuid()));
    room = await db.Conversations.AsNoTracking().SingleAsync(Ct);
    Assert.Null(await access.CheckAsync(room, f.A.Id, ConversationPermission.Attachment, Ct));
    await db.Database.ExecuteSqlInterpolatedAsync(
      $"INSERT INTO user_blocks (blocker_id, blocked_id) VALUES ({f.A.Id.Value}, {f.B.Id.Value})", Ct);
    foreach (var permission in Enum.GetValues<ConversationPermission>())
    {
      Assert.Equal(1903, (await access.CheckAsync(room, f.A.Id, permission, Ct))!.Code);
      Assert.Equal(1900, (await access.CheckAsync(room, f.Stranger.Id, permission, Ct))!.Code);
    }
    await db.Database.ExecuteSqlRawAsync("DELETE FROM user_blocks", Ct);
    var member = await db.ConversationMembers.SingleAsync(value => value.UserId == f.A.Id, Ct);
    member.Revoke();
    await db.SaveChangesAsync(Ct);
    foreach (var permission in Enum.GetValues<ConversationPermission>())
      Assert.Equal(1900, (await access.CheckAsync(room, f.A.Id, permission, Ct))!.Code);
  }

  [Fact]
  public async Task Canonical_UUID_component_order_matches_real_Postgres_UUID_comparison()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    await using var db = f.Database.Open();
    foreach (var (first, second) in new[]
    {
      ("00000001-ffff-ffff-ffff-ffffffffffff", "00000100-0000-0000-0000-000000000000"),
      ("00000000-0001-ffff-ffff-ffffffffffff", "00000000-0100-0000-0000-000000000000"),
      ("00000000-0000-0001-ffff-ffffffffffff", "00000000-0000-0100-0000-000000000000"),
      ("7fffffff-ffff-ffff-ffff-ffffffffffff", "80000000-0000-0000-0000-000000000000")
    })
    {
      var (low, high) = Conversation.CanonicalPair(new UserId(Guid.Parse(second)), new UserId(Guid.Parse(first)));
      Assert.Equal(Guid.Parse(first), low.Value);
      Assert.True(await db.Database.SqlQuery<bool>($"SELECT {low.Value}::uuid < {high.Value}::uuid AS \"Value\"").SingleAsync(Ct));
    }
  }

  [Fact]
  public async Task Durable_text_accepts_4000_Unicode_code_points_with_no_UTF16_truncation()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    var text = string.Concat(Enumerable.Repeat("🎵", 4000));
    var saved = Success(await f.Send(f.A, room.Id, Guid.NewGuid(), text));
    Assert.Equal(text, saved.Text);
    await using var db = f.Database.Open();
    Assert.Equal(text, (await db.ChatMessages.SingleAsync(Ct)).Text);
  }

  [Fact]
  public async Task Initiator_attempts_competing_with_recipient_reply_never_bypass_waiting_or_duplicate_sequence()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    Success(await f.Send(f.A, room.Id, Guid.NewGuid()));
    var attempts = Enumerable.Range(0, 6).Select(_ => f.Send(f.A, room.Id, Guid.NewGuid())).ToList();
    var reply = f.Send(f.B, room.Id, Guid.NewGuid(), "accept");
    var results = await Task.WhenAll(attempts.Append(reply));
    Assert.True((await reply).IsSuccess);
    Assert.All(results.Where(result => !result.IsSuccess), result => Assert.Equal(1901, result.Error!.Code));
    await using var db = f.Database.Open();
    var messages = await db.ChatMessages.OrderBy(message => message.Sequence).ToArrayAsync(Ct);
    Assert.Equal(Enumerable.Range(1, messages.Length).Select(i => (long)i), messages.Select(message => message.Sequence));
    var accepting = messages.Single(message => message.SenderId == f.B.Id);
    Assert.All(messages.Where(message => message.SenderId == f.A.Id && message.Sequence > 1),
      message => Assert.True(message.Sequence > accepting.Sequence));
    Assert.Equal(messages.Length, await db.ChatOutbox.CountAsync(Ct));
  }

  [Fact]
  public async Task Revoked_membership_blocks_history_replay_and_other_participant_sends()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    var nonce = Guid.NewGuid();
    Success(await f.Send(f.A, room.Id, nonce));
    await using var db = f.Database.Open();
    var member = await db.ConversationMembers.SingleAsync(value => value.UserId == f.A.Id, Ct);
    member.Revoke();
    await db.SaveChangesAsync(Ct);
    Assert.Equal(1900, (await f.Send(f.A, room.Id, nonce)).Error!.Code);
    Assert.Equal(1900, (await f.Send(f.B, room.Id, Guid.NewGuid())).Error!.Code);
    Assert.Equal(1, await db.ChatMessages.CountAsync(Ct));
  }

  [Fact]
  public async Task Intro_and_upload_quotas_are_persisted_atomic_rollback_safe_and_reset_only_at_their_bucket_boundary()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    using var provider = f.Provider(f.A, services => services.Configure<SocialWriteQuotaOptions>(options =>
      { options.IntroLimit = 1; options.UploadLimit = 2; }));
    using var scope = provider.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<CozyDbContext>();
    var quota = scope.ServiceProvider.GetRequiredService<ISocialWriteQuota>();
    var now = f.Database.Clock.Now;
    async Task<bool> Reserve(SocialWriteOperation operation, DateTimeOffset at, bool commit = true) =>
      await db.ExecuteInTransactionAsync(async () => (await quota.ReserveAsync(f.A.Id, operation, at, Ct)).Granted, Ct, granted => granted && commit);
    Assert.True(await Reserve(SocialWriteOperation.Intro, now, commit: false));
    Assert.Equal(0L, await Quota(db));
    Assert.True(await Reserve(SocialWriteOperation.Intro, now));
    Assert.False(await Reserve(SocialWriteOperation.Intro, now.AddHours(1)));
    Assert.True(await Reserve(SocialWriteOperation.Intro, now.AddDays(1)));
    Assert.True(await Reserve(SocialWriteOperation.Upload, now));
    Assert.True(await Reserve(SocialWriteOperation.Upload, now));
    Assert.False(await Reserve(SocialWriteOperation.Upload, now.AddMinutes(59)));
    Assert.True(await Reserve(SocialWriteOperation.Upload, now.AddHours(1)));
    Assert.Equal(5L, await Quota(db));
  }

  [Fact]
  public async Task Quota_rejection_rolls_back_intro_transition_and_send_charge()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    using var provider = f.Provider(f.A, services => services.Configure<SocialWriteQuotaOptions>(options => options.IntroLimit = 1));
    using var scope = provider.CreateScope();
    var first = Success(await f.Start(f.A, f.B));
    var second = Success(await f.Start(f.A, f.Stranger));
    Success(await Dispatch<MessageDto>(scope.ServiceProvider, Message(first.Id, Guid.NewGuid())));
    var rejected = await Dispatch<MessageDto>(scope.ServiceProvider, Message(second.Id, Guid.NewGuid()));
    Assert.Equal(105, rejected.Error!.Code);
    Assert.Equal(429, rejected.Error.Status);
    Assert.Equal("Empty", Success(await f.Start(f.A, f.Stranger)).State);
    await using var db = f.Database.Open();
    Assert.Equal(1, await db.ChatMessages.CountAsync(Ct));
    Assert.Equal(2L, await Quota(db));
  }

  [Fact]
  public async Task Invalid_quota_configuration_fails_closed_without_saving_a_message()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    using var provider = f.Provider(f.A, services => services.Configure<SocialWriteQuotaOptions>(options => options.SendLimit = 0));
    using var scope = provider.CreateScope();
    await Assert.ThrowsAsync<OptionsValidationException>(() => Dispatch<MessageDto>(scope.ServiceProvider, Message(room.Id, Guid.NewGuid())));
    await using var db = f.Database.Open();
    Assert.Equal(0, await db.ChatMessages.CountAsync(Ct));
    Assert.Equal(0L, await Quota(db));
    Assert.Equal(DirectConsent.Empty, (await db.Conversations.SingleAsync(Ct)).Consent);
  }

  [Fact]
  public async Task Real_attachment_access_requires_media_readiness_owner_room_and_acceptance_and_binds_once()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    await using var db = f.Database.Open();
    var media = MediaAsset.Create(f.A.Id.Value, "image/png", 100, f.Database.Clock.Now, MediaPurpose.PrivateChat, room.Id);
    media.Complete(100, new string('a', 64), f.Database.Clock.Now);
    Assert.True(media.Finish(media.Claim(f.Database.Clock.Now)!.Value, null));
    var attachment = ChatAttachment.Create(room.Id, f.A.Id, media.Id);
    attachment.MarkReady();
    db.AddRange(media, attachment);
    await db.SaveChangesAsync(Ct);
    Assert.Equal(1902, (await f.Send(f.A, room.Id, Guid.NewGuid(), "caption", attachment.Id)).Error!.Code);
    Success(await f.Send(f.A, room.Id, Guid.NewGuid()));
    Assert.Equal(1902, (await f.Send(f.B, room.Id, Guid.NewGuid(), "first reply", attachment.Id)).Error!.Code);
    Success(await f.Send(f.B, room.Id, Guid.NewGuid()));
    Assert.Equal(1905, (await f.Send(f.B, room.Id, Guid.NewGuid(), "wrong owner", attachment.Id)).Error!.Code);
    using var provider = f.Provider(f.A);
    using var scope = provider.CreateScope();
    var port = scope.ServiceProvider.GetRequiredService<IAttachmentAccess>();
    Assert.Null(await port.ReadyOwnedAsync(attachment.Id, Guid.NewGuid(), f.A.Id, Ct));
    var image = Success(await f.Send(f.A, room.Id, Guid.NewGuid(), "caption", attachment.Id));
    Assert.Equal(attachment.Id, image.AttachmentId);
    await db.Entry(attachment).ReloadAsync(Ct);
    Assert.Equal(image.Id, attachment.MessageId);
    Assert.Equal(1905, (await f.Send(f.A, room.Id, Guid.NewGuid(), "again", attachment.Id)).Error!.Code);
    Assert.Equal(3, await db.ChatMessages.CountAsync(Ct));
  }

  [Fact]
  public async Task Database_enforces_canonical_pairs_dedup_sequences_outbox_shapes_and_typed_user_foreign_keys()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    await using var db = f.Database.Open();
    db.Conversations.Add(Conversation.Direct(f.B.Id, f.A.Id));
    var pair = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
    Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(pair.InnerException).SqlState);
    db.ChangeTracker.Clear();
    await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
      $"UPDATE conversations SET direct_low_user_id = direct_high_user_id WHERE id = {room.Id}", Ct));
    var message = Success(await f.Send(f.A, room.Id, Guid.NewGuid()));
    await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
      $"INSERT INTO conversation_members (conversation_id, user_id, read_sequence, joined_at_sequence, active, generation) VALUES ({room.Id}, {Guid.NewGuid()}, 0, 0, true, 1)", Ct));
    await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
      $"UPDATE chat_messages SET sender_id = {Guid.NewGuid()} WHERE id = {message.Id}", Ct));
    await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(
      "UPDATE chat_outbox SET message_id = NULL WHERE kind = 0", Ct));
    await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(
      "UPDATE chat_outbox SET trace_parent = '00-00000000000000000000000000000000-0000000000000000-01'", Ct));
    db.ChatOutbox.Add(ChatOutbox.ReceiptsChanged(room.Id, f.A.Id, 1, f.Database.Clock.Now, null));
    db.ChatOutbox.Add(ChatOutbox.AccessRevoked(room.Id, f.B.Id, 1, f.Database.Clock.Now, null));
    await db.SaveChangesAsync(Ct);
    db.ChatOutbox.Add(ChatOutbox.ReceiptsChanged(room.Id, f.A.Id, 1, f.Database.Clock.Now, null));
    await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
    Assert.Equal(3, await db.ChatOutbox.AsNoTracking().CountAsync(Ct));
  }

  [Fact]
  public async Task Chat_migration_upgrades_existing_auth_and_profile_without_changing_rows_and_snapshot_is_current()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    await using var db = f.Database.Open();
    var migrator = db.GetService<IMigrator>();
    var profiles = db.Database.GetMigrations().Single(name => name.EndsWith("_AddSocialProfiles", StringComparison.Ordinal));
    await migrator.MigrateAsync(profiles, Ct);
    await db.Database.ExecuteSqlInterpolatedAsync(
      $"INSERT INTO user_profiles (user_id, bio, birth_date, version) VALUES ({f.A.Id.Value}, 'Existing bio', '2000-02-29'::date, 4)", Ct);
    await migrator.MigrateAsync(null, Ct);
    Assert.False(db.Database.HasPendingModelChanges());
    var own = await db.Users.SingleAsync(user => user.Id == f.A.Id, Ct);
    Assert.Equal(f.A.Email, own.Email);
    Assert.Equal(f.A.PasswordHash, own.PasswordHash);
    var profile = await db.UserProfiles.SingleAsync(Ct);
    Assert.Equal("Existing bio", profile.Bio);
    Assert.Equal(new DateOnly(2000, 2, 29), profile.BirthDate);
    Assert.Equal(4L, profile.Version);
    Assert.Equal(0, await db.Conversations.CountAsync(Ct));
    Assert.Equal(0, await db.ConversationReceiptLeases.CountAsync(Ct));
  }

  [Theory]
  [InlineData("matching")]
  [InlineData("omitted")]
  [InlineData("default")]
  public async Task Durable_text_HTTP_rejects_mismatched_room_without_effects_and_accepts_consistent_body_IDs(string bodyId)
  {
    await using var f = await ChatTestFixture.CreateAsync();
    using var host = new WebApplicationFactory<IdentityController>().WithWebHostBuilder(builder =>
    {
      builder.UseEnvironment("Production");
      builder.UseSetting("ConnectionStrings:Cozy", f.Database.ConnectionString);
      builder.UseSetting("Jwt:Key", "cozy-chat-http-test-key-at-least-thirty-two-bytes-long");
      builder.UseSetting("Jwt:Issuer", "cozy-chat-test");
      builder.UseSetting("Jwt:Audience", "cozy");
      builder.UseSetting("Chat:Quotas:SendLimit", "1");
      builder.ConfigureServices(services => services.AddSingleton<TimeProvider>(f.Database.Clock));
    });
    using var client = host.CreateClient();
    using var anonymous = await client.PostAsJsonAsync("api/v1/chat/direct", new { recipientId = f.B.Id.Value }, Ct);
    Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
    using var login = await client.PostAsJsonAsync(RegisterEmailCommand.RouteTemplate,
      new RegisterEmailCommand("chat-http@example.com", "long password??"), Ct);
    var session = (await login.Content.ReadFromJsonAsync<ApiResponse<AuthSessionResponse>>(Ct))!.Data!;
    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
    using var start = await client.PostAsJsonAsync("api/v1/chat/direct", new { recipientId = f.B.Id.Value }, Ct);
    Assert.Equal(HttpStatusCode.OK, start.StatusCode);
    var room = (await start.Content.ReadFromJsonAsync<ApiResponse<ConversationDto>>(Ct))!.Data!;
    Assert.Equal("Empty", room.State);
    Assert.Equal("Bob", room.Title);
    var path = $"api/v1/chat/conversations/{room.Id}/messages";
    var nonce = Guid.NewGuid();
    using var mismatch = await client.PostAsJsonAsync(path,
      new { conversationId = Guid.NewGuid(), clientMessageId = nonce, text = "mismatched private text" }, Ct);
    Assert.Equal(HttpStatusCode.BadRequest, mismatch.StatusCode);
    var error = (await mismatch.Content.ReadFromJsonAsync<ApiResponse<MessageDto>>(Ct))!;
    Assert.False(error.Success);
    Assert.Equal((int)CommonErrorCode.ValidationFailed, error.Code);
    Assert.Null(error.Data);
    Assert.DoesNotContain("mismatched private text", await mismatch.Content.ReadAsStringAsync(Ct));
    await using (var observer = f.Database.Open())
    {
      var unchanged = await observer.Conversations.SingleAsync(Ct);
      Assert.Equal(DirectConsent.Empty, unchanged.Consent);
      Assert.Null(unchanged.InitiatorId);
      Assert.Equal(0L, unchanged.LastSequence);
      Assert.Equal(0L, unchanged.Version);
      Assert.Equal(2, await observer.ConversationMembers.CountAsync(Ct));
      Assert.Equal(0, await observer.ChatMessages.CountAsync(Ct));
      Assert.Equal(0, await observer.ChatOutbox.CountAsync(Ct));
      Assert.Equal(0L, await Quota(observer));
    }
    Success(await f.Send(f.B, room.Id, Guid.NewGuid(), "intro"));
    object payload = bodyId == "omitted"
      ? new { clientMessageId = nonce, text = " reply ", attachmentId = (Guid?)null,
        senderId = f.Stranger.Id.Value, sequence = -1, savedAt = "2000-01-01" }
      : new { conversationId = bodyId == "matching" ? room.Id : Guid.Empty,
        clientMessageId = nonce, text = " reply ", attachmentId = (Guid?)null,
        senderId = f.Stranger.Id.Value, sequence = -1, savedAt = "2000-01-01" };
    using var sent = await client.PostAsJsonAsync(path, payload, Ct);
    Assert.Equal(HttpStatusCode.OK, sent.StatusCode);
    var saved = (await sent.Content.ReadFromJsonAsync<ApiResponse<MessageDto>>(Ct))!.Data!;
    Assert.Equal(session.User.Id, saved.SenderId);
    Assert.Equal(room.Id, saved.ConversationId);
    Assert.Equal(2L, saved.Sequence);
    Assert.Equal(f.Database.Clock.Now, saved.SavedAt);
    using var retry = await client.PostAsJsonAsync(path, payload, Ct);
    Assert.Equal(saved, (await retry.Content.ReadFromJsonAsync<ApiResponse<MessageDto>>(Ct))!.Data);
    using var limited = await client.PostAsJsonAsync(path, new { clientMessageId = Guid.NewGuid(), text = "next" }, Ct);
    Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    Assert.Equal(105, (await limited.Content.ReadFromJsonAsync<ApiResponse<MessageDto>>(Ct))!.Code);
    Assert.NotNull(limited.Headers.RetryAfter);
    Assert.Equal(TimeSpan.FromSeconds(10), limited.Headers.RetryAfter.Delta);
    using var invalid = await client.PostAsJsonAsync(path, new { clientMessageId = Guid.Empty, text = "bad" }, Ct);
    Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    await using var db = f.Database.Open();
    Assert.Equal(2, await db.ChatMessages.CountAsync(Ct));
    Assert.Equal(2, await db.ChatOutbox.CountAsync(Ct));
  }

  private static Task<int> Count(CozyDbContext db, string table) =>
    db.Database.SqlQueryRaw<int>(table switch
    {
      "conversations" => "SELECT count(*)::integer AS \"Value\" FROM conversations",
      "conversation_members" => "SELECT count(*)::integer AS \"Value\" FROM conversation_members",
      "chat_messages" => "SELECT count(*)::integer AS \"Value\" FROM chat_messages",
      "chat_outbox" => "SELECT count(*)::integer AS \"Value\" FROM chat_outbox",
      _ => throw new ArgumentOutOfRangeException(nameof(table))
    }).SingleAsync(Ct);
  private static Task<long> Quota(CozyDbContext db) =>
    db.Database.SqlQueryRaw<long>("SELECT COALESCE(sum(count), 0)::bigint AS \"Value\" FROM social_write_quotas").SingleAsync(Ct);
  private sealed class StagingFailure : SaveChangesInterceptor
  {
    public bool Armed { get; set; }
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
      DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
      Armed ? throw new InvalidOperationException("Injected staging failure.") : new(result);
  }
  private sealed class CommitFailure : DbTransactionInterceptor
  {
    public bool Armed { get; set; }
    public override ValueTask<InterceptionResult> TransactionCommittingAsync(
      DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default) =>
      Armed ? throw new InvalidOperationException("Injected commit failure.") : new(result);
  }
  private sealed class RetryFailure : DbTransactionInterceptor
  {
    public bool Armed { get; set; }
    public int Attempts { get; private set; }
    public override ValueTask<InterceptionResult> TransactionCommittingAsync(
      DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
    {
      if (Armed && ++Attempts == 1)
        throw new PostgresException("Injected serialization retry.", "ERROR", "ERROR", PostgresErrorCodes.SerializationFailure);
      return new(result);
    }
  }
}
