namespace Cozy.Social.Capacity;

using Npgsql;

public sealed record DurabilityResult(long AuditedAcknowledgements, long MissingOrChanged, long LogicalDuplicates, long SequenceGaps)
{
  public bool Complete => AuditedAcknowledgements > 0 && MissingOrChanged == 0 && LogicalDuplicates == 0 && SequenceGaps == 0;
}

public static class DurabilityAudit
{
  public static async Task<DurabilityResult> VerifyAsync(string journal, CancellationToken ct)
  {
    await using var db = new NpgsqlConnection(Fixture.OwnedDatabase());
    await db.OpenAsync(ct);
    long audited = 0, missing = 0;
    foreach (var batch in AckJournal.ReadBatches(journal))
    {
      var found = new Dictionary<Guid, List<AckRecord>>();
      await using var query = new NpgsqlCommand("""
        SELECT id, conversation_id, sender_id, client_message_id, sequence, saved_at, payload_hash, text, attachment_id
        FROM chat_messages WHERE client_message_id = ANY(@nonces)
        """, db);
      query.Parameters.AddWithValue("nonces", batch.Select(record => record.Nonce).ToArray());
      await using var reader = await query.ExecuteReaderAsync(ct);
      while (await reader.ReadAsync(ct))
      {
        var digest = PayloadDigest.Hash(reader.IsDBNull(7) ? null : reader.GetString(7),
          reader.IsDBNull(8) ? null : reader.GetGuid(8));
        var row = new AckRecord(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetGuid(3),
          reader.GetInt64(4), reader.GetFieldValue<DateTime>(5).Ticks, digest);
        if (reader.GetString(6) != digest) row = row with { PayloadHash = "invalid-persisted-payload" };
        if (!found.TryGetValue(row.Nonce, out var rows)) found[row.Nonce] = rows = [];
        rows.Add(row);
      }
      foreach (var record in batch)
      {
        audited++;
        if (!found.TryGetValue(record.Nonce, out var rows) || rows.Count != 1 || rows[0] != record) missing++;
      }
    }
    await using var duplicates = new NpgsqlCommand("""
      SELECT COALESCE(sum(n - 1), 0)::bigint FROM
        (SELECT count(*) n FROM chat_messages GROUP BY sender_id, client_message_id HAVING count(*) > 1) d
      """, db);
    var duplicateCount = Convert.ToInt64(await duplicates.ExecuteScalarAsync(ct));
    await using var gaps = new NpgsqlCommand("""
      SELECT count(*) FROM (
        SELECT sequence, COALESCE(lag(sequence) OVER (PARTITION BY conversation_id ORDER BY sequence), 0) previous
        FROM chat_messages
      ) s WHERE sequence <> previous + 1
      """, db);
    return new(audited, missing, duplicateCount, Convert.ToInt64(await gaps.ExecuteScalarAsync(ct)));
  }
}
