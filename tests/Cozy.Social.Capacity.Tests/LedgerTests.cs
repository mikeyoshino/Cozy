namespace Cozy.Social.Capacity.Tests;

using System.Diagnostics;
using Cozy.Contracts.Features.Chat;
using Cozy.Social.Capacity;
using Xunit;

public sealed class LedgerTests
{
  [Fact]
  public void Completed_entries_are_retired_instead_of_retaining_one_hour_of_fanout()
  {
    var a = Guid.NewGuid();
    var b = Guid.NewGuid();
    var room = Guid.NewGuid();
    var fixture = new CapacityFixture("distributed", [new(a, room, 0), new(b, room, 0)]);
    using var ledger = new DeliveryLedger(fixture, null, 2);
    for (var index = 1; index <= 1000; index++)
    {
      var nonce = Guid.NewGuid();
      var saved = Saved(nonce, room, a, index);
      ledger.Begin(nonce, room, Stopwatch.GetTimestamp(), a);
      ledger.Observe(saved, b);
      ledger.Acknowledge(saved);
      ledger.Observe(saved, a);
      ledger.Observe(saved, a);
    }
    Assert.Equal(0, ledger.ActiveEntries);
    Assert.Equal(2000, ledger.Observed);
    Assert.Equal(ledger.Expected, ledger.Delivery.Snapshot().Samples);
  }

  [Fact]
  public void In_flight_capacity_is_bounded_and_missing_deliveries_are_not_silent()
  {
    var user = Guid.NewGuid();
    var room = Guid.NewGuid();
    using var ledger = new DeliveryLedger(new("hot-party", [new(user, room, 0)]), null, 1);
    var nonce = Guid.NewGuid();
    ledger.Begin(nonce, room, Stopwatch.GetTimestamp(), user);
    ledger.Acknowledge(Saved(nonce, room, user, 1));
    Assert.Throws<InvalidOperationException>(() =>
      ledger.Begin(Guid.NewGuid(), room, Stopwatch.GetTimestamp(), user));
    ledger.Expire(TimeSpan.Zero);
    Assert.Equal(0, ledger.ActiveEntries);
    Assert.Equal(1, ledger.MissingDeliveries);
    Assert.Equal(1, ledger.Expected);
    Assert.Equal(0, ledger.Delivery.Snapshot().Samples);
  }

  [Fact]
  public void Saved_ack_must_match_authoritative_actor_room_nonce_and_sequence()
  {
    var user = Guid.NewGuid();
    var room = Guid.NewGuid();
    using var ledger = new DeliveryLedger(new("distributed", [new(user, room, 0)]), null, 1);
    var nonce = Guid.NewGuid();
    ledger.Begin(nonce, room, Stopwatch.GetTimestamp(), user);
    Assert.Throws<InvalidDataException>(() => ledger.Acknowledge(Saved(nonce, room, Guid.NewGuid(), 1)));
    Assert.Equal(0, ledger.Acknowledged);
  }

  [Fact]
  public void Fractional_histogram_percentiles_do_not_exceed_actual_maximum()
  {
    var recorder = new LatencyRecorder();
    recorder.Record(TimeSpan.FromMilliseconds(25.2));
    Assert.True(recorder.Snapshot().P99Ms <= recorder.Snapshot().MaximumMs);
  }

  [Fact]
  public void Recipient_apply_must_match_the_saved_canonical_message_not_merely_its_nonce()
  {
    var user = Guid.NewGuid();
    var room = Guid.NewGuid();
    using var ledger = new DeliveryLedger(new("distributed", [new(user, room, 0)]), null, 2);
    var nonce = Guid.NewGuid();
    var saved = Saved(nonce, room, user, 1);
    ledger.Begin(nonce, room, Stopwatch.GetTimestamp(), user);
    ledger.Acknowledge(saved);
    Assert.Throws<InvalidDataException>(() => ledger.Observe(saved with { Id = Guid.NewGuid() }, user));
    Assert.Throws<InvalidDataException>(() => ledger.Observe(saved with { Text = "altered" }, user));
    Assert.Equal(0, ledger.Observed);
    ledger.Observe(saved, user);
    Assert.Equal(1, ledger.Observed);
  }

  [Fact]
  public void Apply_arriving_before_ack_is_validated_when_canonical_ack_arrives()
  {
    var user = Guid.NewGuid();
    var room = Guid.NewGuid();
    using var ledger = new DeliveryLedger(new("distributed", [new(user, room, 0)]), null, 2);
    var nonce = Guid.NewGuid();
    var saved = Saved(nonce, room, user, 1);
    ledger.Begin(nonce, room, Stopwatch.GetTimestamp(), user);
    ledger.Observe(saved, user);
    Assert.Throws<InvalidDataException>(() => ledger.Acknowledge(saved with { Id = Guid.NewGuid() }));
    Assert.Equal(0, ledger.Acknowledged);
  }

  public static MessageDto Saved(Guid nonce, Guid room, Guid user, long sequence) =>
    new(Guid.NewGuid(), room, user, nonce, sequence, DateTimeOffset.UtcNow, "capacity", null);
}
