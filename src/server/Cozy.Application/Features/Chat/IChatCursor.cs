namespace Cozy.Application.Features.Chat;

public sealed record ConversationListKey(DateTimeOffset SavedAt, Guid ConversationId);

public interface IChatCursor
{
  string ProtectOlder(Guid actor, Guid room, long generation, long beforeSequence);
  long? UnprotectOlder(string cursor, Guid actor, Guid room, long generation);
  string ProtectList(Guid actor, string section, ConversationListKey key);
  ConversationListKey? UnprotectList(string cursor, Guid actor, string section);
  string ProtectReceipt(Guid actor, Guid room, long generation, long sequence, Guid afterUser);
  Guid? UnprotectReceipt(string cursor, Guid actor, Guid room, long generation, long sequence);
}
