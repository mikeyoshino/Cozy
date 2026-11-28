namespace Cozy.Mobile.Core.Social;

using System.Security.Cryptography;
using System.Text.Json;
using Cozy.Contracts.Features.Chat;

public sealed record PendingSend(Guid ClientMessageId, Guid ConversationId, string? Text, Guid? AttachmentId,
  byte[]? UploadBytes = null, string? UploadContentType = null, string? UploadFileName = null);
public interface ISendJournalStorage
{
  Task<byte[]> KeyAsync(Guid account, CancellationToken ct);
  Task<byte[]?> ReadAsync(Guid account, CancellationToken ct);
  Task WriteAsync(Guid account, byte[] ciphertext, CancellationToken ct);
}
public static class SendJournalCipher
{
  public static byte[] Seal(Guid account, byte[] key, byte[] plaintext)
  {
    var ciphertext = new byte[28 + plaintext.Length];
    RandomNumberGenerator.Fill(ciphertext.AsSpan(0, 12));
    using var cipher = new AesGcm(key, 16);
    cipher.Encrypt(ciphertext.AsSpan(0, 12), plaintext, ciphertext.AsSpan(28), ciphertext.AsSpan(12, 16), account.ToByteArray());
    return ciphertext;
  }
  public static byte[] Open(Guid account, byte[] key, byte[] ciphertext)
  {
    if (ciphertext.Length is < 28 or > 48_000_000) throw new CryptographicException("The send journal is invalid.");
    var plaintext = new byte[ciphertext.Length - 28];
    using var cipher = new AesGcm(key, 16);
    cipher.Decrypt(ciphertext.AsSpan(0, 12), ciphertext.AsSpan(28), ciphertext.AsSpan(12, 16), plaintext, account.ToByteArray());
    return plaintext;
  }
}
public sealed class SendJournal(ISendJournalStorage storage)
{
  private readonly SemaphoreSlim _gate = new(1, 1);
  public async Task<PendingSend[]> LoadAsync(Guid account, CancellationToken ct)
  {
    await _gate.WaitAsync(ct);
    try { return await Read(account, ct); }
    finally { _gate.Release(); }
  }
  public async Task<PendingSend> StageAsync(Guid account, Guid room, string? text, Guid? image, CancellationToken ct,
    byte[]? upload = null, string? contentType = null, string? fileName = null)
  {
    await _gate.WaitAsync(ct);
    try
    {
      var previous = await Read(account, ct);
      if (previous.Length >= 100) throw new SendJournalLimitException("social.drafts.limit");
      if (previous.Sum(x => (long)(x.UploadBytes?.Length ?? 0)) + (upload?.Length ?? 0) > 32 * 1024 * 1024)
        throw new SendJournalLimitException("social.drafts.photo_limit");
      var draft = new PendingSend(Guid.NewGuid(), room, text, image, upload, contentType, fileName);
      await Write(account, [.. previous, draft], ct);
      return draft;
    }
    finally { _gate.Release(); }
  }
  public async Task SavedAsync(Guid account, Guid clientId, CancellationToken ct)
  {
    await _gate.WaitAsync(ct);
    try { await Write(account, (await Read(account, ct)).Where(x => x.ClientMessageId != clientId).ToArray(), ct); }
    finally { _gate.Release(); }
  }
  public async Task ReconcileAsync(Guid account, Guid conversation, MessageDto[] fetched, CancellationToken ct)
  {
    var confirmed = fetched.Where(x => x.SenderId == account && x.ConversationId == conversation).Select(x => x.ClientMessageId).ToHashSet();
    if (confirmed.Count == 0) return;
    await _gate.WaitAsync(ct);
    try
    {
      var previous = await Read(account, ct);
      var remaining = previous.Where(x => x.ConversationId != conversation || !confirmed.Contains(x.ClientMessageId)).ToArray();
      if (remaining.Length != previous.Length) await Write(account, remaining, ct);
    }
    finally { _gate.Release(); }
  }
  private async Task<PendingSend[]> Read(Guid account, CancellationToken ct)
  {
    if (account == Guid.Empty) throw new InvalidOperationException("Sign in before accessing drafts.");
    var bytes = await storage.ReadAsync(account, ct);
    if (bytes is null) return [];
    return JsonSerializer.Deserialize<PendingSend[]>(SendJournalCipher.Open(account, await storage.KeyAsync(account, ct), bytes)) ??
      throw new CryptographicException("The send journal is invalid.");
  }
  private async Task Write(Guid account, PendingSend[] items, CancellationToken ct) =>
    await storage.WriteAsync(account, SendJournalCipher.Seal(account, await storage.KeyAsync(account, ct), JsonSerializer.SerializeToUtf8Bytes(items)), ct);
}
