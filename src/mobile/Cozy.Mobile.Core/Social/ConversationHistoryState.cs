namespace Cozy.Mobile.Core.Social;

using Cozy.Contracts.Features.Chat;

public sealed class ConversationHistoryState
{
  private readonly Dictionary<Guid, MessageDto> _items = [];
  public long After { get; private set; }
  public MessageDto[] Items => _items.Values.OrderBy(x => x.Sequence).ToArray();
  public void Acknowledged(MessageDto message) => _items[message.Id] = message;
  public void Fetched(MessageDto[] messages)
  {
    foreach (var message in messages) Acknowledged(message);
    // A send acknowledgement is not evidence that intervening history was fetched.
    if (messages.Length > 0) After = Math.Max(After, messages.Max(x => x.Sequence));
  }
  public void Evict(IEnumerable<Guid> ids) { foreach (var id in ids) _items.Remove(id); }
  public void Clear() { _items.Clear(); After = 0; }
}
