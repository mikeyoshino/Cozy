namespace Cozy.Api.Features.Chat;

using System.Globalization;
using System.Security.Cryptography;
using Cozy.Application.Features.Chat;
using Microsoft.AspNetCore.DataProtection;

public sealed class ChatCursor(IDataProtectionProvider provider) : IChatCursor
{
  private readonly IDataProtector _older = provider.CreateProtector("social.chat.history.older.v1");
  private readonly IDataProtector _list = provider.CreateProtector("social.chat.conversations.v1");
  private readonly IDataProtector _receipt = provider.CreateProtector("social.chat.receipts.v1");

  public string ProtectReceipt(Guid actor, Guid room, long generation, long sequence, Guid afterUser) =>
    _receipt.Protect(string.Create(CultureInfo.InvariantCulture, $"{actor:N}|{room:N}|{generation}|{sequence}|{afterUser:N}"));

  public Guid? UnprotectReceipt(string cursor, Guid actor, Guid room, long generation, long sequence)
  {
    var fields = Read(_receipt, cursor);
    if (fields is not { Length: 5 } || !Uuid(fields[0], out var owner) || owner != actor ||
        !Uuid(fields[1], out var conversation) || conversation != room ||
        !Positive(fields[2], out var version) || version != generation ||
        !Positive(fields[3], out var message) || message != sequence || !Uuid(fields[4], out var user))
      return null;
    return user;
  }

  public string ProtectOlder(Guid actor, Guid room, long generation, long beforeSequence)
  {
    if (actor == Guid.Empty || room == Guid.Empty || generation <= 0 || beforeSequence <= 0)
      throw new ArgumentException("A history cursor requires an owner, room, generation and sequence.");
    return _older.Protect(string.Create(CultureInfo.InvariantCulture, $"{actor:N}|{room:N}|{generation}|{beforeSequence}"));
  }

  public long? UnprotectOlder(string cursor, Guid actor, Guid room, long generation)
  {
    var fields = Read(_older, cursor);
    if (fields is not { Length: 4 } || !Uuid(fields[0], out var owner) || owner != actor ||
        !Uuid(fields[1], out var conversation) || conversation != room ||
        !Positive(fields[2], out var version) || version != generation ||
        !Positive(fields[3], out var sequence))
      return null;
    return sequence;
  }

  public string ProtectList(Guid actor, string section, ConversationListKey key)
  {
    if (actor == Guid.Empty || key.ConversationId == Guid.Empty || !Section(section) ||
        key.SavedAt.Offset != TimeSpan.Zero || key.SavedAt.Ticks % TimeSpan.TicksPerMicrosecond != 0)
      throw new ArgumentException("A list cursor requires an owner, section and canonical ranking key.");
    return _list.Protect(string.Create(CultureInfo.InvariantCulture, $"{actor:N}|{section}|{key.SavedAt.Ticks}|{key.ConversationId:N}"));
  }

  public ConversationListKey? UnprotectList(string cursor, Guid actor, string section)
  {
    var fields = Read(_list, cursor);
    if (fields is not { Length: 4 } || !Uuid(fields[0], out var owner) || owner != actor ||
        fields[1] != section || !Section(section) ||
        !long.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) ||
        ticks < DateTimeOffset.MinValue.Ticks || ticks > DateTimeOffset.MaxValue.Ticks ||
        ticks % TimeSpan.TicksPerMicrosecond != 0 || !Uuid(fields[3], out var room))
      return null;
    return new(new DateTimeOffset(ticks, TimeSpan.Zero), room);
  }

  private static bool Section(string section) => section is "established" or "incoming" or "waiting";
  private static bool Uuid(string field, out Guid value) => Guid.TryParseExact(field, "N", out value) && value != Guid.Empty;
  private static bool Positive(string field, out long value) =>
    long.TryParse(field, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value > 0;

  private static string[]? Read(IDataProtector protector, string cursor)
  {
    if (string.IsNullOrWhiteSpace(cursor) || cursor.Length > 1024) return null;
    try { return protector.Unprotect(cursor).Split('|'); }
    catch (CryptographicException) { return null; }
    catch (FormatException) { return null; }
  }
}
