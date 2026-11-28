namespace Cozy.Social.Capacity;

using System.Collections.Concurrent;
using System.Diagnostics;
using Cozy.Contracts.Features.Chat;

public sealed class DeliveryLedger : IDisposable
{
  private readonly ConcurrentDictionary<Guid, Entry> _entries = new();
  private readonly Dictionary<Guid, Membership> _members;
  private readonly int _maximumEntries;
  private int _active;
  private long _observed;
  private long _expected;
  private long _acknowledged;
  private long _totalObserved;
  private long _totalExpected;
  private long _totalAcknowledged;
  private long _errors;
  private long _missing;
  private readonly AckJournal? _journal;
  public WindowCounters? Windows { get; set; }
  public LatencyRecorder Acknowledgement { get; } = new();
  public LatencyRecorder Delivery { get; } = new();

  public DeliveryLedger(CapacityFixture fixture, string? journalPath = null, int maximumEntries = 65_536)
  {
    ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumEntries);
    _maximumEntries = maximumEntries;
    _members = fixture.Participants.GroupBy(p => p.ConversationId).ToDictionary(
      group => group.Key, group => new Membership(group.Select(p => p.UserId).ToArray()));
    if (journalPath is not null) _journal = new AckJournal(journalPath);
  }

  public void Begin(Guid nonce, Guid room, long startedAt, Guid sender, bool measured = true, string? payloadHash = null)
  {
    var members = _members[room];
    if (nonce == Guid.Empty || !members.Index.ContainsKey(sender))
      throw new InvalidDataException("A send must belong to an eligible workload actor.");
    if (Interlocked.Increment(ref _active) > _maximumEntries)
    {
      Interlocked.Decrement(ref _active);
      Failure();
      throw new InvalidOperationException("Capacity delivery ledger is full; workload cannot qualify.");
    }
    if (!_entries.TryAdd(nonce, new(startedAt, room, sender, members, measured, payloadHash)))
    {
      Interlocked.Decrement(ref _active);
      throw new InvalidDataException("Duplicate logical workload nonce.");
    }
  }

  public void Acknowledge(MessageDto message)
  {
    if (!_entries.TryGetValue(message.ClientMessageId, out var entry))
      throw new InvalidDataException("An acknowledgement must match an active workload send.");
    lock (entry)
    {
      if (entry.Retired || entry.Acknowledged || message.Id == Guid.Empty || message.Sequence <= 0 ||
          message.ConversationId != entry.Room || message.SenderId != entry.Sender ||
          message.SavedAt.Offset != TimeSpan.Zero ||
          (entry.PayloadHash is not null && PayloadDigest.Hash(message.Text, message.AttachmentId) != entry.PayloadHash) ||
          (entry.Canonical is not null && entry.Canonical != AckJournal.Record(message)))
        throw new InvalidDataException("Saved acknowledgement did not match the requested logical message.");
      entry.Canonical = AckJournal.Record(message);
      _journal?.Append(message);
      entry.Acknowledged = true;
      Interlocked.Increment(ref _totalAcknowledged);
      Interlocked.Add(ref _totalExpected, entry.Members.Users.Length);
      Interlocked.Add(ref _totalObserved, entry.Applied);
      if (entry.Measured)
      {
        Interlocked.Increment(ref _acknowledged);
        Windows?.Acknowledge(Stopwatch.GetTimestamp());
        Interlocked.Add(ref _expected, entry.Members.Users.Length);
        Interlocked.Add(ref _observed, entry.Applied);
        Acknowledgement.Record(Stopwatch.GetElapsedTime(entry.StartedAt));
        foreach (var microseconds in entry.AppliedMicroseconds)
          if (microseconds != 0) Delivery.Record(TimeSpan.FromMicroseconds(microseconds));
      }
      RetireIfComplete(message.ClientMessageId, entry);
    }
  }

  private void Observe(Guid nonce, Guid user)
  {
    if (!_entries.TryGetValue(nonce, out var entry)) return;
    lock (entry)
    {
      if (entry.Retired) return;
      if (!entry.Members.Index.TryGetValue(user, out var index))
        throw new InvalidDataException("Delivery reached an ineligible workload participant.");
      var mask = 1L << (index % 64);
      if ((entry.Seen[index / 64] & mask) != 0) return;
      entry.Seen[index / 64] |= mask;
      var elapsed = Stopwatch.GetElapsedTime(entry.StartedAt);
      entry.AppliedMicroseconds[index] = Math.Max(1, elapsed.Ticks / TimeSpan.TicksPerMicrosecond);
      entry.Applied++;
      if (entry.Acknowledged)
      {
        Interlocked.Increment(ref _totalObserved);
        if (entry.Measured)
        {
          Interlocked.Increment(ref _observed);
          Delivery.Record(elapsed);
        }
      }
      RetireIfComplete(nonce, entry);
    }
  }

  public void Observe(MessageDto message, Guid user)
  {
    if (!_entries.TryGetValue(message.ClientMessageId, out var entry)) return;
    lock (entry)
    {
      if (entry.Retired) return;
      var canonical = AckJournal.Record(message);
      if (message.Id == Guid.Empty || message.Sequence <= 0 || message.ConversationId != entry.Room ||
          message.SenderId != entry.Sender || (entry.PayloadHash is not null && canonical.PayloadHash != entry.PayloadHash) ||
          (entry.Canonical is not null && entry.Canonical != canonical))
        throw new InvalidDataException("Applied recipient DTO does not match the canonical saved message.");
      entry.Canonical ??= canonical;
      Observe(message.ClientMessageId, user);
    }
  }

  public void Expire(TimeSpan timeout)
  {
    foreach (var (nonce, entry) in _entries)
    {
      lock (entry)
      {
        if (entry.Retired || Stopwatch.GetElapsedTime(entry.StartedAt) < timeout) continue;
        if (entry.Acknowledged) Interlocked.Add(ref _missing, entry.Members.Users.Length - entry.Applied);
        else Failure();
        Retire(nonce, entry);
      }
    }
  }

  public void Abandon(Guid nonce)
  {
    if (!_entries.TryGetValue(nonce, out var entry)) return;
    lock (entry)
    {
      if (!entry.Retired && !entry.Acknowledged) Retire(nonce, entry);
    }
  }

  private void RetireIfComplete(Guid nonce, Entry entry)
  {
    if (entry.Acknowledged && entry.Applied == entry.Members.Users.Length) Retire(nonce, entry);
  }

  private void Retire(Guid nonce, Entry entry)
  {
    entry.Retired = true;
    if (_entries.TryRemove(nonce, out _)) Interlocked.Decrement(ref _active);
  }

  public void Failure()
  {
    Interlocked.Increment(ref _errors);
    Windows?.Error(Stopwatch.GetTimestamp());
  }
  public long Errors => Volatile.Read(ref _errors);
  public long Acknowledged => Volatile.Read(ref _acknowledged);
  public long TotalAcknowledged => Volatile.Read(ref _totalAcknowledged);
  public long TotalExpected => Volatile.Read(ref _totalExpected);
  public long TotalObserved => Volatile.Read(ref _totalObserved);
  public long Expected => Volatile.Read(ref _expected);
  public long Observed => Volatile.Read(ref _observed);
  public long MissingDeliveries => Volatile.Read(ref _missing);
  public int ActiveEntries => Volatile.Read(ref _active);
  public bool AllAcknowledgedApplied => Volatile.Read(ref _totalExpected) > 0 &&
    Volatile.Read(ref _totalExpected) == Volatile.Read(ref _totalObserved) && MissingDeliveries == 0;
  public void FlushJournal() => _journal?.Flush();
  public void Dispose() => _journal?.Dispose();

  private sealed class Membership(Guid[] users)
  {
    public Guid[] Users { get; } = users;
    public Dictionary<Guid, int> Index { get; } = users.Select((user, index) => (user, index))
      .ToDictionary(pair => pair.user, pair => pair.index);
  }

  private sealed class Entry(long startedAt, Guid room, Guid sender, Membership members, bool measured, string? payloadHash)
  {
    public long StartedAt { get; } = startedAt;
    public Guid Room { get; } = room;
    public Guid Sender { get; } = sender;
    public Membership Members { get; } = members;
    public bool Measured { get; } = measured;
    public string? PayloadHash { get; } = payloadHash;
    public long[] Seen { get; } = new long[(members.Users.Length + 63) / 64];
    public long[] AppliedMicroseconds { get; } = new long[members.Users.Length];
    public int Applied;
    public bool Acknowledged;
    public bool Retired;
    public AckRecord? Canonical;
  }
}
