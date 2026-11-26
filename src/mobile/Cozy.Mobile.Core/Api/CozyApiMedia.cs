namespace Cozy.Mobile.Core.Api;

using Cozy.Contracts.Features.Media;
using Cozy.Mobile.Core.Feed;

public sealed partial class CozyApi
{

  public Task<ApiResult<MediaUploadSession>> CreateMediaUploadAsync(CreateMediaUpload input, string key, CancellationToken ct = default) =>
    SendAsync<MediaUploadSession>(HttpMethod.Post, "api/v2/media/uploads", input, ct, key);

  public Task<ApiResult<bool>> UploadFeedMediaAsync(Guid id, StreamContent content, CancellationToken ct = default) =>
    SendAsync<bool>(HttpMethod.Put, $"api/v2/media/uploads/{id}/content", content, ct);

  public Task<ApiResult<MediaStatusDetails>> CompleteFeedMediaAsync(Guid id, CancellationToken ct = default) =>
    SendAsync<MediaStatusDetails>(HttpMethod.Post, $"api/v2/media/uploads/{id}/complete", null, ct);

  public Task<ApiResult<MediaStatusDetails>> GetFeedMediaStatusAsync(Guid id, CancellationToken ct = default) =>
    SendAsync<MediaStatusDetails>(HttpMethod.Get, $"api/v2/media/{id}/status", null, ct);

  public Task<ApiResult<bool>> DeleteFeedMediaAsync(Guid id, CancellationToken ct = default) =>
    SendAsync<bool>(HttpMethod.Delete, $"api/v2/media/{id}", null, ct);


  private readonly PublicImageCache images = imageCache ?? new PublicImageCache();

  private Uri? LocalImage(string path)
  {
    var server = httpClient.BaseAddress;
    if (server is null || !Uri.TryCreate(server, path, out var uri) || uri.UserInfo.Length != 0 ||
      uri.GetLeftPart(UriPartial.Authority) != server.GetLeftPart(UriPartial.Authority))
    {
      return null;
    }

    return uri;
  }

  public async Task<Stream> OpenFeedImageAsync(string relativePath, CancellationToken ct = default)
  {
    ct.ThrowIfCancellationRequested();
    var uri = LocalImage(relativePath) ?? throw new ArgumentException("Invalid image origin.", nameof(relativePath));
    if (uri.AbsolutePath.StartsWith("/api/v2/media/", StringComparison.Ordinal))
    {
      return await httpClient.GetStreamAsync(uri, ct).ConfigureAwait(false);
    }

    if (!uri.AbsolutePath.StartsWith("/media/artists/", StringComparison.Ordinal))
    {
      throw new ArgumentException("Invalid image route.", nameof(relativePath));
    }

    return (await PublicImageAsync(uri, false, ct).ConfigureAwait(false))!;
  }

  public async Task PrefetchFeedImageAsync(string path, CancellationToken ct = default)
  {
    ct.ThrowIfCancellationRequested();
    var uri = LocalImage(path);
    if (uri is null || !uri.AbsolutePath.StartsWith("/media/artists/", StringComparison.Ordinal))
    {
      return;
    }

    if (!await images.PrefetchSlots.WaitAsync(0, ct).ConfigureAwait(false))
    {
      return;
    }

    try { using var unused = await PublicImageAsync(uri, true, ct).ConfigureAwait(false); }
    finally { images.PrefetchSlots.Release(); }
  }

  private async Task<Stream?> PublicImageAsync(Uri uri, bool speculative, CancellationToken ct)
  {
    var slot = images.RequestSlot(uri);
    await slot.WaitAsync(ct).ConfigureAwait(false);
    try
    {
      if (images.Open(uri) is { } cached)
      {
        return cached;
      }

      if (speculative)
      {
        using var head = new HttpRequestMessage(HttpMethod.Head, uri);
        using var policy = await httpClient.SendAsync(head, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        if (PublicImageCache.FreshUntil(policy) is null)
        {
          return null;
        }
      }
      var response = await httpClient.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
      try
      {
        response.EnsureSuccessStatusCode();
        if (PublicImageCache.FreshUntil(response) is not { } expires)
        {
          if (speculative)
          {
            return null;
          }
          // As in HttpClient.GetStreamAsync, the caller owns the transport stream.
          var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
          response.Content = null;
          return stream;
        }
        var length = checked((int)response.Content.Headers.ContentLength!.Value);
        var data = new byte[length];
        using var body = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        await body.ReadExactlyAsync(data, ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        images.Put(uri, data, expires);
        return speculative ? null : new MemoryStream(data, writable: false);
      }
      finally { response.Dispose(); }
    }
    finally { slot.Release(); }
  }
}
