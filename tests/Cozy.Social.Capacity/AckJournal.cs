namespace Cozy.Social.Capacity;

using System.Security.Cryptography;
using System.Text.Json;
using Cozy.Contracts.Features.Chat;

public static class PayloadDigest
{
  public static string Hash(string? text, Guid? attachmentId) => Convert.ToHexStringLower(
    SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { Text = text, AttachmentId = attachmentId })));
}

public sealed record AckRecord(Guid Id, Guid Room, Guid Sender, Guid Nonce, long Sequence, long SavedUtcTicks, string PayloadHash);

public sealed class AckJournal : IDisposable
{
  private const int Magic = 0x43415A31;
  private readonly FileStream _stream;
  private readonly BinaryWriter _writer;
  private readonly object _gate = new();
  public static AckRecord Record(MessageDto message) => new(message.Id, message.ConversationId, message.SenderId,
    message.ClientMessageId, message.Sequence, message.SavedAt.UtcTicks, PayloadDigest.Hash(message.Text, message.AttachmentId));

  public AckJournal(string path)
  {
    CapacityOptions.OwnedPath(path);
    _stream = new(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 65_536, FileOptions.SequentialScan);
    _writer = new(_stream);
    _writer.Write(Magic);
  }

  public void Append(MessageDto message)
  {
    lock (_gate)
    {
      _writer.Write(message.Id.ToByteArray());
      _writer.Write(message.ConversationId.ToByteArray());
      _writer.Write(message.SenderId.ToByteArray());
      _writer.Write(message.ClientMessageId.ToByteArray());
      _writer.Write(message.Sequence);
      _writer.Write(message.SavedAt.UtcTicks);
      _writer.Write(Convert.FromHexString(PayloadDigest.Hash(message.Text, message.AttachmentId)));
    }
  }

  public void Flush()
  {
    lock (_gate) { _writer.Flush(); _stream.Flush(flushToDisk: true); }
  }

  public static IEnumerable<AckRecord[]> ReadBatches(string path, int batchSize = 1000)
  {
    ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);
    using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
    using var reader = new BinaryReader(stream);
    if (reader.ReadInt32() != Magic || (stream.Length - 4) % 112 != 0)
      throw new InvalidDataException("Saved acknowledgement journal is truncated or has an invalid format.");
    while (stream.Position < stream.Length)
    {
      var batch = new List<AckRecord>(batchSize);
      while (batch.Count < batchSize && stream.Position < stream.Length)
        batch.Add(new(new(reader.ReadBytes(16)), new(reader.ReadBytes(16)), new(reader.ReadBytes(16)),
          new(reader.ReadBytes(16)), reader.ReadInt64(), reader.ReadInt64(),
          Convert.ToHexStringLower(reader.ReadBytes(32))));
      yield return batch.ToArray();
    }
  }

  public void Dispose()
  {
    lock (_gate) { _writer.Flush(); _stream.Flush(flushToDisk: true); _writer.Dispose(); }
  }
}
