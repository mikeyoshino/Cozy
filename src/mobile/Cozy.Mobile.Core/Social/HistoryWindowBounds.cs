namespace Cozy.Mobile.Core.Social;

using Cozy.Contracts.Features.Chat;

public sealed record HistoryTrim(Guid[] EvictedIds, bool HasNewerGap);

public static class HistoryWindowBounds
{
  public static HistoryTrim Trim(MessageDto[] messages, int maximum, bool preserveOlder)
  {
    ArgumentOutOfRangeException.ThrowIfLessThan(maximum, 1);
    if (messages.Length <= maximum) return new([], false);
    var ordered = messages.OrderBy(x => x.Sequence).ToArray();
    var removed = preserveOlder ? ordered.Skip(maximum) : ordered.Take(ordered.Length - maximum);
    return new(removed.Select(x => x.Id).ToArray(), preserveOlder);
  }
}
