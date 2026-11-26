namespace Cozy.Mobile.Core.Feed;

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cozy.Contracts.Features.Feed.V2;

public sealed record DraftVenue(Guid Id, string Name);
public sealed record DraftPhoto(string Id, Guid? MediaId = null, string? Status = null);
public sealed record LocalPhoto(string Id, string Path, string Key, Guid? MediaId = null);
public sealed record PendingPost(Guid PostId, string Status, long Version, string Text, bool Retryable = false);
public sealed class FeedDraft
{
  public string Text { get; set; } = "";
  public string Key { get; set; } = Guid.NewGuid().ToString();
  public DraftVenue? Venue { get; set; }
  public List<DraftPhoto> Photos { get; set; } = [];
  public List<MentionInput> Mentions { get; set; } = [];
}

public sealed class FeedDraftStore(string root, string? token)
{
  private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
  private readonly SemaphoreSlim gate = new(1);
  public string DirectoryPath { get; } = Path.Combine(root, "feed", AccountKey(token));

  public async Task<T?> LoadAsync<T>(string name, CancellationToken ct)
  {
    var path = Path.Combine(DirectoryPath, name + ".json");
    foreach (var candidate in new[] { path, path + ".bak" })
    {
      if (!File.Exists(candidate))
      {
        continue;
      }

      try
      {
        using var stream = File.OpenRead(candidate);
        return await JsonSerializer.DeserializeAsync<T>(stream, Json, ct);
      }
      catch (JsonException) { }
      catch (IOException) { }
    }
    return default;
  }

  public async Task SaveAsync<T>(string name, T value, CancellationToken ct)
  {
    var path = Path.Combine(DirectoryPath, name + ".json");
    var data = JsonSerializer.SerializeToUtf8Bytes(value, Json);
    await gate.WaitAsync(ct);
    try
    {
      Directory.CreateDirectory(DirectoryPath);
      await File.WriteAllBytesAsync(path + ".tmp", data, ct);
      if (File.Exists(path))
      {
        File.Replace(path + ".tmp", path, path + ".bak");
      }
      else
      {
        File.Move(path + ".tmp", path);
      }
    }
    finally { gate.Release(); }
  }

  private static string AccountKey(string? token)
  {
    if (token is null)
    {
      return "anonymous";
    }

    try
    {
      var part = token.Split('.')[1].Replace('-', '+').Replace('_', '/');
      using var claims = JsonDocument.Parse(Convert.FromBase64String(part.PadRight((part.Length + 3) / 4 * 4, '=')));
      token = claims.RootElement.GetProperty("sub").GetString() ?? token;
    }
    catch (Exception) { }
    return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)))[..24];
  }
}
