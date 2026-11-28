namespace Cozy.Mobile.Tests;

using System.Reflection;
using System.Text;
using Xunit;

public sealed class SocialDurabilityTests
{
  [Fact]
  public void Older_history_window_eviction_keeps_old_anchor_and_reports_a_newer_gap_without_dropping_pending_drafts()
  {
    var type = typeof(Cozy.Mobile.Core.Api.CozyApi).Assembly.GetType("Cozy.Mobile.Core.Social.HistoryWindowBounds");
    Assert.NotNull(type);
    var room = Guid.NewGuid();
    var actor = Guid.NewGuid();
    var messages = Enumerable.Range(1, 550).Select(i => new Cozy.Contracts.Features.Chat.MessageDto(
      Guid.NewGuid(), room, actor, Guid.NewGuid(), i, DateTimeOffset.UtcNow, "Saved", null)).ToArray();
    var result = type.GetMethod("Trim")!.Invoke(null, [messages, 500, true])!;
    var evicted = Assert.IsType<Guid[]>(result.GetType().GetProperty("EvictedIds")!.GetValue(result));
    Assert.Equal(messages.Skip(500).Select(x => x.Id), evicted);
    Assert.True((bool)result.GetType().GetProperty("HasNewerGap")!.GetValue(result)!);
    result = type.GetMethod("Trim")!.Invoke(null, [messages, 500, false])!;
    Assert.Equal(messages.Take(50).Select(x => x.Id), Assert.IsType<Guid[]>(result.GetType().GetProperty("EvictedIds")!.GetValue(result)));
    Assert.False((bool)result.GetType().GetProperty("HasNewerGap")!.GetValue(result)!);
  }

  [Fact]
  public async Task Root_session_account_change_cancels_old_transport_scope_and_repeat_activation_is_idempotent()
  {
    var store = new Cozy.Mobile.Core.Auth.InMemoryAuthStore();
    await store.SetTokenAsync("test-token-a");
    using var session = new Cozy.Mobile.Core.Social.SocialSession(store, new Uri("http://127.0.0.1:9"),
      Microsoft.Extensions.Logging.Abstractions.NullLogger<Cozy.Mobile.Core.Social.SocialSession>.Instance);
    var account = Guid.NewGuid();
    session.Activate(account, "test-token-a");
    var generation = session.Generation;
    var lifetime = session.Lifetime;
    session.Activate(account, "test-token-a");
    Assert.Equal(generation, session.Generation);
    await store.SetTokenAsync("test-token-b");
    Assert.True(lifetime.IsCancellationRequested);
    Assert.Equal(Guid.Empty, session.AccountId);
    Assert.False(session.Current(generation));
    session.Activate(Guid.NewGuid(), "test-token-b");
    Assert.True(session.Generation > generation);
    await store.ClearAsync();
    Assert.Equal(Guid.Empty, session.AccountId);
  }

  [Fact]
  public void Draft_cipher_authenticates_account_and_does_not_store_plaintext()
  {
    var type = typeof(Cozy.Mobile.Core.Api.CozyApi).Assembly.GetType("Cozy.Mobile.Core.Social.SendJournalCipher");
    Assert.NotNull(type);
    var account = Guid.NewGuid();
    var key = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
    var body = Encoding.UTF8.GetBytes("private unsent message");
    var ciphertext = (byte[])type.GetMethod("Seal")!.Invoke(null, [account, key, body])!;
    Assert.DoesNotContain("private unsent message", Encoding.UTF8.GetString(ciphertext));
    Assert.Equal(body, (byte[])type.GetMethod("Open")!.Invoke(null, [account, key, ciphertext])!);
    Assert.Throws<TargetInvocationException>(() => type.GetMethod("Open")!.Invoke(null, [Guid.NewGuid(), key, ciphertext]));
  }

  [Fact]
  public void Read_tracker_ignores_background_and_unsaved_drafts()
  {
    var type = typeof(Cozy.Mobile.Core.Api.CozyApi).Assembly.GetType("Cozy.Mobile.Core.Social.ForegroundReadTracker");
    Assert.NotNull(type);
    var tracker = Activator.CreateInstance(type)!;
    type.GetMethod("Display")!.Invoke(tracker, [5L, true]);
    Assert.Equal(0L, type.GetProperty("VisibleSequence")!.GetValue(tracker));
    type.GetMethod("SetForeground")!.Invoke(tracker, [true]);
    type.GetMethod("Display")!.Invoke(tracker, [9L, false]);
    Assert.Equal(0L, type.GetProperty("VisibleSequence")!.GetValue(tracker));
    type.GetMethod("Display")!.Invoke(tracker, [5L, true]);
    Assert.Equal(5L, type.GetProperty("VisibleSequence")!.GetValue(tracker));
    type.GetMethod("SetForeground")!.Invoke(tracker, [false]);
    type.GetMethod("Display")!.Invoke(tracker, [10L, true]);
    Assert.Equal(0L, type.GetProperty("VisibleSequence")!.GetValue(tracker));
  }
}
