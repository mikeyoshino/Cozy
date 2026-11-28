namespace Cozy.Social.Capacity.Tests;

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Net.WebSockets;
using System.Diagnostics;
using System.Net;
using Cozy.Social.Capacity;
using Cozy.Contracts.Features.Chat;
using Xunit;

public sealed class ProtocolTests
{
  [Fact]
  public void One_hour_windows_use_exact_ack_boundaries_without_rounding_away_the_last_minute()
  {
    var windows = new WindowCounters(TimeSpan.FromHours(1), 10_000, 0, 1000);
    for (var second = 0; second < 3600; second++)
      for (var message = 0; message < 200; message++) windows.Acknowledge(second * 1000L);
    windows.Acknowledge(3_600_000);
    windows.Online(9999, 65_000);
    windows.Online(10_000, 66_000);
    windows.Finish(3_600_000);
    Assert.Equal(60, windows.Count);
    Assert.Equal(9999, windows.Snapshot(1).MinimumOnline);
    Assert.Equal(10_000, windows.Snapshot(2).MinimumOnline);
    Assert.Equal(12_000, windows.Snapshot(59).Accepted);
    Assert.Equal(TimeSpan.FromSeconds(60), windows.Duration(59));
  }

  [Fact]
  public void Window_counters_reject_unmeasurable_duration_and_clock()
  {
    Assert.Throws<ArgumentOutOfRangeException>(() => new WindowCounters(TimeSpan.Zero, 1, 0, 1000));
    Assert.Throws<ArgumentOutOfRangeException>(() => new WindowCounters(TimeSpan.FromMinutes(1), 1, 0, 0));
  }

  [Fact]
  public void Acknowledgement_journal_roundtrips_every_long_sequence_and_microsecond_timestamp_in_bounded_batches()
  {
    var path = "capacity-ledger-test-" + Guid.NewGuid().ToString("N") + ".bin";
    var saved = LedgerTests.Saved(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 9_007_199_254_740_993);
    try
    {
      using (var journal = new AckJournal(path))
      {
        journal.Append(saved);
        journal.Append(saved with { ClientMessageId = Guid.NewGuid(), Sequence = saved.Sequence + 1 });
        journal.Flush();
      }
      var batches = AckJournal.ReadBatches(path, 1).ToArray();
      Assert.Equal(2, batches.Length);
      Assert.Equal(saved.Sequence, batches[0][0].Sequence);
      Assert.Equal(saved.SavedAt.UtcTicks, batches[0][0].SavedUtcTicks);
      Assert.Equal(PayloadDigest.Hash(saved.Text, saved.AttachmentId), batches[0][0].PayloadHash);
      using (var incomplete = new FileStream(path, FileMode.Append)) incomplete.WriteByte(1);
      Assert.Throws<InvalidDataException>(() => AckJournal.ReadBatches(path).ToArray());
    }
    finally { File.Delete(path); }
  }

  [Fact]
  public void Synthetic_image_is_a_real_decodable_png_stream_not_a_fabricated_success_payload()
  {
    var image = MediaWorkload.Png(8, 4);
    Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, image[..8]);
    Assert.Equal(8, BinaryPrimitives.ReadInt32BigEndian(image.AsSpan(16)));
    Assert.Equal(4, BinaryPrimitives.ReadInt32BigEndian(image.AsSpan(20)));
    using var compressed = new MemoryStream();
    var offset = 8;
    while (offset < image.Length)
    {
      var bytes = BinaryPrimitives.ReadInt32BigEndian(image.AsSpan(offset));
      if (Encoding.ASCII.GetString(image, offset + 4, 4) == "IDAT") compressed.Write(image, offset + 8, bytes);
      offset += bytes + 12;
    }
    compressed.Position = 0;
    using var decoded = new ZLibStream(compressed, CompressionMode.Decompress);
    using var pixels = new MemoryStream();
    decoded.CopyTo(pixels);
    Assert.Equal((8 * 3 + 1) * 4, pixels.Length);
  }

  [Fact]
  public async Task Invalid_fault_manifest_never_reaches_a_process_operation()
  {
    var node = new OwnedNode(-1, 0, "http://127.0.0.1:53401", "Cozy.Api.dll", "", "dotnet.exe", ".", "--not-owned", "api");
    await Assert.ThrowsAsync<InvalidDataException>(() =>
      OwnedRuntime.ValidateProcessAsync(node, Guid.NewGuid(), CancellationToken.None));
  }

  [Fact]
  public void Failover_pool_and_online_counts_keep_logical_participants_distinct()
  {
    var one = new Uri("http://127.0.0.1:53401");
    var two = new Uri("http://127.0.0.1:53402");
    var pool = new ApiPool([one, two]);
    pool.MarkDown(one);
    Assert.Equal(two, pool.Select(0, one));
    var online = new OnlineTracker(2);
    online.Set(0, true); online.Set(0, true); online.Set(1, true);
    online.ResetMinimum();
    online.Set(1, false); online.Set(1, true);
    Assert.Equal(2, online.Count);
    Assert.Equal(1, online.Minimum);
  }

  [Theory]
  [InlineData("cozy_social_dev", 57680)]
  [InlineData("cozy_social_capacity_owned", 5432)]
  public void Database_guard_never_accepts_native_database_or_shared_default_port(string database, int port) =>
    Assert.Throws<InvalidOperationException>(() => Fixture.ValidateDatabase(
      $"Host=127.0.0.1;Port={port};Database={database};Username=cozy_capacity"));

  [Fact]
  public void Current_private_invalidation_kind_drives_message_catchup_without_join_or_send_hub_calls()
  {
    var room = Guid.NewGuid();
    Assert.True(SocialProtocol.MessageInvalidation(new(room, 9_007_199_254_740_993, 1, "MessageSaved"), room));
    Assert.False(SocialProtocol.MessageInvalidation(new(Guid.NewGuid(), 10, 1, "MessageSaved"), room));
    Assert.False(SocialProtocol.MessageInvalidation(new(room, 10, 1, "ReceiptsChanged"), room));
    Assert.False(SocialProtocol.MessageInvalidation(new(room, 10, 1, "message"), room));
  }

  [Fact]
  public void WebSocket_startup_transport_failures_are_counted_without_aborting_remaining_connection_attempts()
  {
    Assert.True(Program.IsConnectionFailure(new WebSocketException()));
    Assert.True(Program.IsConnectionFailure(new HttpRequestException()));
    Assert.True(Program.IsConnectionFailure(new IOException()));
    Assert.True(Program.IsConnectionFailure(new OperationCanceledException()));
    Assert.False(Program.IsConnectionFailure(new InvalidDataException()));
  }

  [Fact]
  public async Task Saturated_send_admission_ends_at_the_configured_workload_window_instead_of_offering_for_hours()
  {
    using var gate = new SemaphoreSlim(0, 1);
    var started = Stopwatch.GetTimestamp();
    var admitted = await Program.WaitForSendSlotAsync(gate, started,
      TimeSpan.FromMilliseconds(25), CancellationToken.None);
    Assert.False(admitted);
    Assert.Equal(0, gate.CurrentCount);
    Assert.True(Stopwatch.GetElapsedTime(started) < TimeSpan.FromSeconds(5));
  }

  [Fact]
  public async Task Send_admission_keeps_available_slots_but_never_admits_after_the_window()
  {
    using var gate = new SemaphoreSlim(1, 1);
    Assert.True(await Program.WaitForSendSlotAsync(gate, Stopwatch.GetTimestamp(),
      TimeSpan.FromSeconds(5), CancellationToken.None));
    Assert.Equal(0, gate.CurrentCount);
    gate.Release();
    Assert.False(await Program.WaitForSendSlotAsync(gate, Stopwatch.GetTimestamp(),
      TimeSpan.Zero, CancellationToken.None));
    Assert.Equal(1, gate.CurrentCount);
  }

  [Theory]
  [InlineData(HttpStatusCode.BadGateway, true)]
  [InlineData(HttpStatusCode.ServiceUnavailable, true)]
  [InlineData(HttpStatusCode.Unauthorized, false)]
  [InlineData(HttpStatusCode.Forbidden, false)]
  [InlineData(HttpStatusCode.TooManyRequests, false)]
  [InlineData(HttpStatusCode.Conflict, false)]
  [InlineData(HttpStatusCode.BadRequest, false)]
  [InlineData(HttpStatusCode.InternalServerError, false)]
  public void Only_transient_gateway_failures_are_retryable_for_idempotent_fixture_membership_preparation(
    HttpStatusCode status, bool retryable)
  {
    Assert.Equal(retryable, Fixture.IsMembershipPreparationRetryable(new HttpRequestException("Test status", null, status)));
  }
}
