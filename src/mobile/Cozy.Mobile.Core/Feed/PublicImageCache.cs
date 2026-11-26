namespace Cozy.Mobile.Core.Feed;

/// <summary>Only explicitly public, fresh images enter this bounded process-memory cache.</summary>
public sealed class PublicImageCache
{
  internal const int MaxImageBytes = 1024 * 1024;
  private const int MaxBytes = 8 * MaxImageBytes;
  private const int MaxEntries = 24;
  private sealed record Entry(byte[] Bytes, DateTimeOffset Expires);
  private readonly Dictionary<Uri, Entry> entries = [];
  private readonly LinkedList<Uri> recent = [];
  private readonly object gate = new();
  private int bytes;
  internal readonly SemaphoreSlim PrefetchSlots = new(2);
  private readonly SemaphoreSlim[] requests = Enumerable.Range(0, 8).Select(_ => new SemaphoreSlim(1)).ToArray();
  internal SemaphoreSlim RequestSlot(Uri uri) => requests[(uint)uri.GetHashCode() % requests.Length];

  internal Stream? Open(Uri uri)
  {
    lock (gate)
    {
      if (!entries.TryGetValue(uri, out var entry))
      {
        return null;
      }

      if (entry.Expires <= DateTimeOffset.UtcNow) { Remove(uri); return null; }
      recent.Remove(uri); recent.AddLast(uri);
      return new MemoryStream(entry.Bytes, writable: false);
    }
  }

  internal void Put(Uri uri, byte[] data, DateTimeOffset expires)
  {
    lock (gate)
    {
      Remove(uri);
      while (entries.Count >= MaxEntries || bytes + data.Length > MaxBytes)
      {
        Remove(recent.First!.Value);
      }

      entries.Add(uri, new(data, expires)); recent.AddLast(uri); bytes += data.Length;
    }
  }

  private void Remove(Uri uri)
  {
    if (entries.Remove(uri, out var entry)) { recent.Remove(uri); bytes -= entry.Bytes.Length; }
  }

  internal static DateTimeOffset? FreshUntil(HttpResponseMessage response)
  {
    var headers = response.Headers;
    var control = headers.CacheControl;
    if (response.StatusCode != System.Net.HttpStatusCode.OK || control is not { Public: true, Private: false, NoCache: false, NoStore: false } ||
        headers.Vary.Count != 0 || headers.Contains("Set-Cookie") || control.Extensions.Count != 0 ||
        response.Content.Headers.ContentLength is not (> 0 and <= MaxImageBytes) ||
        response.Content.Headers.ContentType?.MediaType?.StartsWith("image/", StringComparison.OrdinalIgnoreCase) != true)
    {
      return null;
    }

    var now = DateTimeOffset.UtcNow;
    var date = headers.Date ?? now;
    var lifetime = control.MaxAge ?? (response.Content.Headers.Expires - date);
    if (lifetime is null || lifetime <= TimeSpan.Zero)
    {
      return null;
    }

    var age = headers.Age ?? TimeSpan.Zero;
    if (now - date > age)
    {
      age = now - date;
    }

    var remaining = lifetime.Value - age;
    if (remaining <= TimeSpan.Zero)
    {
      return null;
    }

    return now + (remaining < TimeSpan.FromHours(1) ? remaining : TimeSpan.FromHours(1));
  }
}
