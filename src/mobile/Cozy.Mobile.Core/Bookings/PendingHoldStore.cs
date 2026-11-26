namespace Cozy.Mobile.Core.Bookings;

using System.Text.Json;
using Cozy.Contracts.Features.Promotions;

public sealed record PendingHold(HoldInput Request, string ProductName);

/// <summary>Device-local, per-account journal of confirmed requests awaiting a definitive response.</summary>
public sealed class PendingHoldStore(string directory)
{
  private static readonly object Gate = new();

  public IReadOnlyList<PendingHold> Read(Guid account, Guid venue)
  {
    lock (Gate)
    {
      return Load(PathFor(account, venue));
    }
  }

  public PendingHold Remember(Guid account, HoldInput request, string productName)
  {
    lock (Gate)
    {
      var path = PathFor(account, request.VenueId);
      var entries = Load(path);
      var existing = entries.Find(entry => SameIntent(entry.Request, request));
      if (existing is not null)
      {
        return existing;
      }

      var pending = new PendingHold(request, productName);
      entries.Add(pending);
      Save(path, entries);
      return pending;
    }
  }

  public void Complete(Guid account, HoldInput request)
  {
    lock (Gate)
    {
      var path = PathFor(account, request.VenueId);
      var entries = Load(path);
      if (entries.RemoveAll(entry => entry.Request.RequestKey == request.RequestKey) > 0)
      {
        Save(path, entries);
      }
    }
  }

  private string PathFor(Guid account, Guid venue) => Path.Combine(directory, $"{account:N}-{venue:N}.json");

  private static bool SameIntent(HoldInput left, HoldInput right) =>
    left with { RequestKey = right.RequestKey, TicketLines = null } == right with { TicketLines = null } &&
    (left.TicketLines ?? []).OrderBy(line => line.TicketTypeId)
      .SequenceEqual((right.TicketLines ?? []).OrderBy(line => line.TicketTypeId));

  private static List<PendingHold> Load(string path) =>
    File.Exists(path) ? JsonSerializer.Deserialize<List<PendingHold>>(File.ReadAllBytes(path))
      ?? throw new InvalidDataException("Invalid booking request journal.") : [];

  private void Save(string path, List<PendingHold> entries)
  {
    if (entries.Count == 0)
    {
      File.Delete(path);
      return;
    }
    Directory.CreateDirectory(directory);
    var temporary = path + ".tmp";
    using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
    {
      JsonSerializer.Serialize(stream, entries);
      stream.Flush(flushToDisk: true);
    }
    File.Move(temporary, path, overwrite: true);
  }
}
