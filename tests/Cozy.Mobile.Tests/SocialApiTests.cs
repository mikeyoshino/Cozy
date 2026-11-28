namespace Cozy.Mobile.Tests;

using System.Text.Json;
using System.Globalization;
using Cozy.Contracts.Features.Chat;
using Cozy.Contracts.Features.Chat.GetMessages;
using Cozy.Contracts.Features.Chat.ListConversations;
using Cozy.Contracts.Features.Genres.GetGenres;
using Cozy.Contracts.Features.Parties;
using Cozy.Contracts.Features.Profiles;
using Xunit;

public sealed class SocialApiTests
{
  private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

  [Fact]
  public void Own_profile_birth_date_roundtrips_and_public_profile_excludes_private_fields()
  {
    var own = new OwnProfileDto(
      Guid.Parse("5f1b1c1e-0000-0000-0000-000000000001"),
      "Owner",
      "Bio",
      new DateOnly(1998, 02, 14),
      new[] { Guid.Parse("5f1b1c1e-0000-0000-0000-000000000002") },
      Guid.Parse("5f1b1c1e-0000-0000-0000-000000000003"),
      new[] { Guid.Parse("5f1b1c1e-0000-0000-0000-000000000004") },
      42L,
      false,
      false);

    var ownJson = JsonSerializer.Serialize(own, JsonOptions);
    using var ownDocument = JsonDocument.Parse(ownJson);
    Assert.Equal("1998-02-14", ownDocument.RootElement.GetProperty("birthDate").GetString());

    var ownRoundtrip = JsonSerializer.Deserialize<OwnProfileDto>(ownJson, JsonOptions);
    Assert.NotNull(ownRoundtrip);
    Assert.Equal(new DateOnly(1998, 02, 14), ownRoundtrip.BirthDate);

    var profile = new PublicProfileDto(
      Guid.Parse("5f1b1c1e-0000-0000-0000-000000000006"),
      "Public",
      "Bio",
      28,
      Guid.Parse("5f1b1c1e-0000-0000-0000-000000000007"),
      new[] { Guid.Parse("5f1b1c1e-0000-0000-0000-000000000008") },
      [
        new GenreDto(
        Guid.Parse("5f1b1c1e-0000-0000-0000-000000000005"),
        "indie",
        "Indie")
      ]);

    var publicJson = JsonSerializer.Serialize(profile, JsonOptions);
    using var publicDocument = JsonDocument.Parse(publicJson);
    Assert.Equal(28, publicDocument.RootElement.GetProperty("selfDeclaredAge").GetInt32());
    Assert.False(publicDocument.RootElement.TryGetProperty("birthDate", out _));
    Assert.False(publicDocument.RootElement.TryGetProperty("email", out _));
    Assert.False(publicDocument.RootElement.TryGetProperty("phone", out _));
    Assert.False(publicDocument.RootElement.TryGetProperty("password", out _));
    Assert.False(publicDocument.RootElement.TryGetProperty("token", out _));
  }

  [Fact]
  public void Party_capacity_and_sequences_roundtrip_above_int32_max()
  {
    var capacity = (long)int.MaxValue + 1234;
    var approvedCount = (long)int.MaxValue + 4321;
    var sequence = (long)int.MaxValue + 55;
    var startsAt = DateTimeOffset.Parse("2026-12-01T10:00:00+00:00");
    var endsAt = DateTimeOffset.Parse("2026-12-01T16:00:00+00:00");

    var party = new PartyDto(
      Guid.Parse("5f1b1c1e-0000-0000-0000-000000000010"),
      Guid.Parse("5f1b1c1e-0000-0000-0000-000000000011"),
      Guid.Parse("5f1b1c1e-0000-0000-0000-000000000012"),
      "Afterparty",
      Guid.Parse("5f1b1c1e-0000-0000-0000-000000000013"),
      "Bangkok",
      startsAt,
      endsAt,
      "Asia/Bangkok",
      capacity,
      approvedCount,
      20,
      40,
      "open",
      "approved",
      77L);

    var partyRoundtrip = JsonSerializer.Deserialize<PartyDto>(JsonSerializer.Serialize(party, JsonOptions), JsonOptions);
    Assert.NotNull(partyRoundtrip);
    Assert.Equal(capacity, partyRoundtrip.Capacity);
    Assert.Equal(approvedCount, partyRoundtrip.ApprovedCount);

    var message = new MessageDto(
      Guid.Parse("5f1b1c1e-0000-0000-0000-000000000020"),
      Guid.Parse("5f1b1c1e-0000-0000-0000-000000000021"),
      Guid.Parse("5f1b1c1e-0000-0000-0000-000000000022"),
      Guid.Parse("5f1b1c1e-0000-0000-0000-000000000023"),
      sequence,
      DateTimeOffset.Parse("2026-12-01T10:05:00+00:00"),
      "hello",
      Guid.Parse("5f1b1c1e-0000-0000-0000-000000000024"));

    var messageRoundtrip = JsonSerializer.Deserialize<MessageDto>(JsonSerializer.Serialize(message, JsonOptions), JsonOptions);
    Assert.NotNull(messageRoundtrip);
    Assert.Equal(sequence, messageRoundtrip.Sequence);
  }

  [Fact]
  public void Social_invalidation_payload_contains_no_message_body_or_image_bytes()
  {
    var invalidation = new SocialInvalidation(
      Guid.Parse("5f1b1c1e-0000-0000-0000-000000000030"),
      (long)int.MaxValue + 1,
      19L,
      "receipt");

    var json = JsonSerializer.Serialize(invalidation, JsonOptions);
    using var document = JsonDocument.Parse(json);
    var names = document.RootElement.EnumerateObject().Select(property => property.Name).OrderBy(name => name).ToArray();

    Assert.Equal(new[] { "conversationId", "highWaterSequence", "kind", "version" }, names);
    Assert.False(document.RootElement.TryGetProperty("text", out _));
    Assert.False(document.RootElement.TryGetProperty("messageBody", out _));
    Assert.False(document.RootElement.TryGetProperty("imageBytes", out _));
    Assert.False(document.RootElement.TryGetProperty("photoBytes", out _));
    Assert.False(document.RootElement.TryGetProperty("rawUrl", out _));
    Assert.False(document.RootElement.TryGetProperty("token", out _));

    var roundtrip = JsonSerializer.Deserialize<SocialInvalidation>(json, JsonOptions);
    Assert.NotNull(roundtrip);
    Assert.Equal("receipt", roundtrip.Kind);

    Assert.Equal("/hubs/social", SocialRealtimeEvents.Route);
    Assert.Equal("SocialChanged", SocialRealtimeEvents.Changed);
  }

  [Fact]
  public void Conversation_row_metadata_roundtrips_long_counts_microseconds_and_missing_legacy_fields()
  {
    const long sequence = 9007199254740993;
    var id = Guid.Parse("5f1b1c1e-0000-0000-0000-000000000040");
    var savedAt = DateTimeOffset.Parse("2026-11-27T10:05:00.123456Z");
    var row = new ConversationDto(id, "Direct", "Accepted", "Bob", sequence, 0, sequence,
      savedAt, string.Concat(Enumerable.Repeat("🎵", 160)), true, false, sequence);
    var json = JsonSerializer.Serialize(row, JsonOptions);
    var roundtrip = JsonSerializer.Deserialize<ConversationDto>(json, JsonOptions);
    Assert.Equal(row, roundtrip);
    using var document = JsonDocument.Parse(json);
    Assert.Equal(sequence, document.RootElement.GetProperty("unreadCount").GetInt64());
    Assert.Equal(savedAt, document.RootElement.GetProperty("lastMessageAt").GetDateTimeOffset());
    Assert.False(document.RootElement.TryGetProperty("imageBytes", out _));
    Assert.False(document.RootElement.TryGetProperty("imageUrl", out _));
    Assert.False(document.RootElement.TryGetProperty("senderId", out _));
    var legacy = JsonSerializer.Deserialize<ConversationDto>(
      $$"""{"id":"{{id}}","kind":"Direct","state":"Accepted","title":"Bob","lastSequence":2,"ownReadSequence":0,"version":2}""",
      JsonOptions);
    Assert.Equal(new ConversationDto(id, "Direct", "Accepted", "Bob", 2, 0, 2), legacy);
    var attachment = row with { LastMessagePreview = null };
    Assert.Null(JsonSerializer.Deserialize<ConversationDto>(
      JsonSerializer.Serialize(attachment, JsonOptions), JsonOptions)!.LastMessagePreview);
  }

  [Fact]
  public void Shared_chat_paths_preserve_defaults_windows_and_filters_with_URI_escaping_and_invariant_numbers()
  {
    var room = Guid.Parse("5f1b1c1e-0000-0000-0000-000000000040");
    const string cursor = "a+b/c= &?#🎵";
    const string escaped = "a%2Bb%2Fc%3D%20%26%3F%23%F0%9F%8E%B5";
    const long after = 9007199254740993;
    var originalCulture = CultureInfo.CurrentCulture;
    try
    {
      var culture = (CultureInfo)CultureInfo.GetCultureInfo("fr-FR").Clone();
      culture.NumberFormat.NegativeSign = "negative";
      CultureInfo.CurrentCulture = culture;
      Assert.Equal($"api/v1/chat/conversations/{room}/messages?limit=50", new GetMessagesQuery(room).Path);
      Assert.Equal("api/v1/chat/conversations?limit=30&section=established", new ListConversationsQuery().Path);
      var older = new GetMessagesQuery(room, cursor, Limit: 7);
      Assert.Equal($"api/v1/chat/conversations/{room}/messages?limit=7&before={escaped}", older.Path);
      var forward = new GetMessagesQuery(room, AfterSequence: after, Limit: 9);
      Assert.Equal($"api/v1/chat/conversations/{room}/messages?limit=9&afterSequence=9007199254740993", forward.Path);
      Assert.Equal($"api/v1/chat/conversations/{room}/messages?limit=1&afterSequence=0",
        new GetMessagesQuery(room, AfterSequence: 0, Limit: 1).Path);
      var list = new ListConversationsQuery(cursor, 3, "incoming");
      Assert.Equal($"api/v1/chat/conversations?limit=3&section=incoming&cursor={escaped}", list.Path);
      Assert.Equal("api/v1/chat/conversations?limit=3&section=incoming%26actorId%3Dnot-trusted",
        new ListConversationsQuery(Limit: 3, Section: "incoming&actorId=not-trusted").Path);
      Assert.Equal("api/v1/chat/conversations?limit=3&section=waiting&cursor=", new ListConversationsQuery("", 3, "waiting").Path);
      Assert.Equal($"api/v1/chat/conversations/{room}/messages?limit=7&before={escaped}&afterSequence=0",
        new GetMessagesQuery(room, cursor, 0, 7).Path);
      Assert.EndsWith("?limit=-1&afterSequence=-1", new GetMessagesQuery(room, AfterSequence: -1, Limit: -1).Path);
      Assert.Equal(cursor, Uri.UnescapeDataString(older.Path.Split("&before=", StringSplitOptions.None)[1]));
      Assert.Equal(cursor, Uri.UnescapeDataString(list.Path.Split("&cursor=", StringSplitOptions.None)[1]));
      foreach (var query in new object[] { older, forward, list })
      {
        var json = JsonSerializer.Serialize(query, JsonOptions);
        Assert.DoesNotContain("\"path\"", json);
        Assert.DoesNotContain("\"actorId\"", json);
        Assert.Equal(query, JsonSerializer.Deserialize(json, query.GetType(), JsonOptions));
      }
    }
    finally
    {
      CultureInfo.CurrentCulture = originalCulture;
    }
  }
}
