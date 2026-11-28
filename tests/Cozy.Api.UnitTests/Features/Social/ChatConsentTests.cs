namespace Cozy.Api.UnitTests.Features.Social;

using System.Reflection;
using Cozy.Domain.Common;
using Cozy.Domain.Features.Chat;
using Cozy.Contracts.Features.Chat.SendMessage;
using Cozy.Api.Shared.Errors;
using Cozy.Domain.Features.Identity;
using Xunit;

public sealed class ChatConsentTests
{
  private static readonly UserId A = new(Guid.Parse("00000001-ffff-ffff-ffff-ffffffffffff"));
  private static readonly UserId B = new(Guid.Parse("00000100-0000-0000-0000-000000000000"));
  private static Type RoomType => Required("Conversation");

  [Fact]
  public void Reversed_opening_has_canonical_pair_and_does_not_reserve_introduction()
  {
    var room = Direct(B, A);
    Assert.Equal(A, Property<UserId?>(room, "DirectLowUserId"));
    Assert.Equal(B, Property<UserId?>(room, "DirectHighUserId"));
    Assert.Null(Property<UserId?>(room, "InitiatorId"));
    Assert.Equal("Empty", Property<object>(room, "Consent").ToString());
    Send(room, A);
    Assert.Equal(A, Property<UserId?>(room, "InitiatorId"));
    Assert.Equal("Waiting", Property<object>(room, "Consent").ToString());
  }

  [Fact]
  public void Either_participant_can_commit_first_text_and_other_text_accepts()
  {
    var room = Direct(A, B);
    Send(room, B);
    Assert.Equal(B, Property<UserId?>(room, "InitiatorId"));
    Send(room, A);
    Assert.Equal("Accepted", Property<object>(room, "Consent").ToString());
    Send(room, A, true);
    Send(room, B, true);
  }

  [Fact]
  public void Initiator_cannot_send_twice_while_waiting()
  {
    var room = Direct(A, B);
    Send(room, A);
    Assert.Equal("chat_intro_waiting", Rule(() => Send(room, A)).Code);
    Assert.Equal("Waiting", Property<object>(room, "Consent").ToString());
  }

  [Theory]
  [InlineData(false, false)]
  [InlineData(true, false)]
  [InlineData(true, true)]
  public void Images_including_first_reply_are_rejected_before_acceptance(bool waiting, bool initiator)
  {
    var room = Direct(A, B);
    if (waiting) Send(room, A);
    Assert.Equal("chat_intro_text_only", Rule(() => Send(room, initiator ? A : B, true)).Code);
    Assert.Equal(waiting ? "Waiting" : "Empty", Property<object>(room, "Consent").ToString());
  }

  [Fact]
  public void Stranger_cannot_mutate_consent()
  {
    var room = Direct(A, B);
    Assert.Equal("chat_forbidden", Rule(() => Send(room, new UserId(Guid.NewGuid()))).Code);
    Assert.Null(Property<UserId?>(room, "InitiatorId"));
  }

  [Fact]
  public void Empty_and_self_pairs_are_invalid()
  {
    Assert.Equal("chat_invalid", Rule(() => Direct(A, A)).Code);
    Assert.Equal("chat_invalid", Rule(() => Direct(default, A)).Code);
  }

  [Fact]
  public void Sequence_and_version_are_checked_monotonic_longs()
  {
    var room = Direct(A, B);
    var allocate = RoomType.GetMethod("AllocateSequence")!;
    Assert.Equal(1L, allocate.Invoke(room, null));
    Assert.Equal(2L, allocate.Invoke(room, null));
    Assert.Equal(2L, Property<long>(room, "LastSequence"));
    Assert.Equal(2L, Property<long>(room, "Version"));
    RoomType.GetProperty("LastSequence")!.SetValue(room, long.MaxValue);
    Assert.IsType<OverflowException>(Assert.Throws<TargetInvocationException>(() => allocate.Invoke(room, null)).InnerException);
  }

  internal static Type Required(string name)
  {
    var type = typeof(User).Assembly.GetType($"Cozy.Domain.Features.Chat.{name}");
    Assert.NotNull(type);
    return type;
  }

  [Fact]
  public void Membership_generation_changes_on_revoke_and_rejoin_without_retaining_old_read_state()
  {
    var member = ConversationMember.Join(Guid.NewGuid(), A, 2);
    Assert.True(member.Active);
    Assert.Equal(1L, member.Generation);
    member.Revoke();
    member.Revoke();
    Assert.False(member.Active);
    Assert.Equal(2L, member.Generation);
    member.Reactivate(9);
    Assert.True(member.Active);
    Assert.Equal(3L, member.Generation);
    Assert.Equal(9L, member.JoinedAtSequence);
    Assert.Equal(9L, member.ReadSequence);
    Assert.Throws<DomainException>(() => member.Reactivate(10));
  }

  [Fact]
  public void Attachment_metadata_checks_room_owner_readiness_and_single_binding()
  {
    var room = Guid.NewGuid();
    var attachment = ChatAttachment.Create(room, A, Guid.NewGuid());
    var message = Guid.NewGuid();
    Assert.Throws<DomainException>(() => attachment.Bind(A, room, message));
    attachment.MarkReady();
    Assert.Throws<DomainException>(() => attachment.Bind(B, room, message));
    Assert.Throws<DomainException>(() => attachment.Bind(A, Guid.NewGuid(), message));
    attachment.Bind(A, room, message);
    attachment.Bind(A, room, message);
    Assert.Equal(message, attachment.MessageId);
    Assert.Throws<DomainException>(() => attachment.Bind(A, room, Guid.NewGuid()));
  }

  [Theory]
  [InlineData("chat_intro_waiting", 1901, 409)]
  [InlineData("chat_intro_text_only", 1902, 422)]
  [InlineData("chat_attachment_unavailable", 1905, 503)]
  [InlineData("chat_invalid", 100, 400)]
  [InlineData("chat_forbidden", 102, 403)]
  public void Chat_domain_errors_are_finite_safe_codes(string code, int expected, int status)
  {
    var error = DomainErrors.ToApiError(new DomainException(code, "Safe domain rule."));
    Assert.Equal(expected, error.Code);
    Assert.Equal(status, error.Status);
  }

  [Fact]
  public void Text_validation_counts_Unicode_code_points_not_UTF16_units()
  {
    var validator = new SendMessageValidator();
    var command = new SendMessageCommand(Guid.NewGuid(), Guid.NewGuid(), string.Concat(Enumerable.Repeat("🎵", 4000)), null);
    Assert.True(validator.Validate(command).IsValid);
    Assert.False(validator.Validate(command with { Text = command.Text + "🎵" }).IsValid);
    Assert.False(validator.Validate(command with { Text = "  " }).IsValid);
    Assert.False(validator.Validate(command with { ClientMessageId = Guid.Empty }).IsValid);
    Assert.True(validator.Validate(command with { Text = null, AttachmentId = Guid.NewGuid() }).IsValid);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Saved_message_factory_enforces_the_Unicode_bound_even_for_attachment_captions(bool hasAttachment)
  {
    var room = Guid.NewGuid();
    var nonce = Guid.NewGuid();
    var now = new DateTimeOffset(2026, 11, 27, 0, 0, 0, TimeSpan.Zero);
    var text = string.Concat(Enumerable.Repeat("🎵", 4000));
    Guid? attachment = hasAttachment ? Guid.NewGuid() : null;
    var saved = ChatMessage.Saved(room, A, nonce, 1, now, text, attachment, new string('a', 64));
    Assert.Equal(text, saved.Text);
    var rejected = Assert.Throws<DomainException>(() =>
      ChatMessage.Saved(room, A, nonce, 1, now, text + "🎵", attachment, new string('a', 64)));
    Assert.Equal("chat_invalid", rejected.Code);
  }

  [Fact]
  public void Saved_message_factory_preserves_UTC_normalization_at_microsecond_precision()
  {
    var now = new DateTimeOffset(2026, 11, 27, 19, 0, 0, TimeSpan.FromHours(7)).AddTicks(1234567);
    var saved = ChatMessage.Saved(Guid.NewGuid(), A, Guid.NewGuid(), 1, now, "hello", null, new string('a', 64));
    Assert.Equal(TimeSpan.Zero, saved.SavedAt.Offset);
    Assert.Equal(now.ToUniversalTime().AddTicks(-7), saved.SavedAt);
  }
  private static object Direct(UserId a, UserId b) => RoomType.GetMethod("Direct")!.Invoke(null, [a, b])!;
  private static void Send(object room, UserId actor, bool image = false) =>
    RoomType.GetMethod("ApplyDirectSend")!.Invoke(room, [actor, image]);
  private static T Property<T>(object value, string name) => (T)value.GetType().GetProperty(name)!.GetValue(value)!;
  private static DomainException Rule(Action action) =>
    Assert.IsType<DomainException>(Assert.Throws<TargetInvocationException>(action).InnerException);
}
