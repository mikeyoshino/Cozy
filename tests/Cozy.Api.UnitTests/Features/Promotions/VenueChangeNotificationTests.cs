namespace Cozy.Api.UnitTests.Features.Promotions;

using Cozy.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

public sealed partial class BookingConcurrencyTests
{
  [Fact]
  public async Task Stock_notifications_reach_listeners_only_after_commit()
  {
    await using var db = new CozyDbContext(options);
    await using var listener = new NpgsqlConnection(db.Database.GetConnectionString());
    await listener.OpenAsync(ct);
    var received = new List<string>();
    listener.Notification += (_, message) => received.Add(message.Payload);
    await using var listen = new NpgsqlCommand("LISTEN cozy_venue_changes", listener);
    await listen.ExecuteNonQueryAsync(ct);

    var session = await Run(staff, service => service.SaveInventory(id, null,
      new("T1", "Main", 2, 100, clock.Time, clock.Time.AddHours(2), true), ct));
    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
    timeout.CancelAfter(TimeSpan.FromSeconds(10));
    await listener.WaitAsync(timeout.Token);
    Assert.Equal(new[] { id.ToString() }, received);
    received.Clear();

    // The inventory trigger runs, but a subsequent rollback must leave every subscriber untouched.
    await using var writer = new NpgsqlConnection(db.Database.GetConnectionString());
    await writer.OpenAsync(ct);
    await using (var transaction = await writer.BeginTransactionAsync(ct))
    {
      await using var update = new NpgsqlCommand("UPDATE table_sessions SET price = price + 1 WHERE id = @id", writer, transaction);
      update.Parameters.AddWithValue("id", session.Id);
      Assert.Equal(1, await update.ExecuteNonQueryAsync(ct));
      await transaction.RollbackAsync(ct);
    }

    // A committed marker on the same connection establishes a deterministic delivery boundary.
    await using var marker = new NpgsqlCommand("SELECT pg_notify('cozy_venue_changes', 'marker')", writer);
    await marker.ExecuteNonQueryAsync(ct);
    while (!received.Contains("marker"))
    {
      await listener.WaitAsync(timeout.Token);
    }
    Assert.Equal(new[] { "marker" }, received);
  }
}
