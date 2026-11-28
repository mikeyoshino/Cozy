namespace Cozy.Mobile.Core.Social;

using System.Security.Cryptography;
using System.Text.Json;
using Cozy.Contracts.Features.Parties.CreateParty;

public sealed class PartyCreationJournal(ISendJournalStorage storage)
{
  private readonly SemaphoreSlim _gate = new(1, 1);
  private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
  public async Task<CreatePartyCommand> PrepareAsync(Guid account, CreatePartyCommand payload, CancellationToken ct)
  {
    await _gate.WaitAsync(ct);
    try
    {
      var previous = await ReadAsync(account, ct);
      payload = payload with { ClientCreationId = null };
      if (previous is not null && previous with { ClientCreationId = null } == payload) return previous;
      var command = payload with { ClientCreationId = Guid.NewGuid() };
      await WriteAsync(account, command, ct);
      return command;
    }
    finally { _gate.Release(); }
  }
  public async Task ConfirmedAsync(Guid account, Guid clientCreationId, CancellationToken ct)
  {
    await _gate.WaitAsync(ct);
    try
    {
      if ((await ReadAsync(account, ct))?.ClientCreationId == clientCreationId)
        await WriteAsync(account, null, ct);
    }
    finally { _gate.Release(); }
  }
  private async Task<CreatePartyCommand?> ReadAsync(Guid account, CancellationToken ct)
  {
    if (account == Guid.Empty) throw new InvalidOperationException("Sign in before creating a party.");
    var bytes = await storage.ReadAsync(account, ct);
    if (bytes is null) return null;
    var command = JsonSerializer.Deserialize<CreatePartyCommand>(
      SendJournalCipher.Open(account, await storage.KeyAsync(account, ct), bytes), Json);
    if (command is not null && (command.ClientCreationId is null || command.ClientCreationId == Guid.Empty))
      throw new CryptographicException("The party creation journal is invalid.");
    return command;
  }
  private async Task WriteAsync(Guid account, CreatePartyCommand? command, CancellationToken ct) =>
    await storage.WriteAsync(account, SendJournalCipher.Seal(account, await storage.KeyAsync(account, ct),
      JsonSerializer.SerializeToUtf8Bytes(command, Json)), ct);
}
