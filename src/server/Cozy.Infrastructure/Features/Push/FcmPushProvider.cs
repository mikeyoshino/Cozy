namespace Cozy.Infrastructure.Features.Push;

using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cozy.Application.Features.Push;

public sealed class FcmPushProvider(HttpClient http, IConfiguration configuration)
{
  private readonly SemaphoreSlim _gate = new(1, 1);
  private string? _accessToken;
  private DateTimeOffset _validUntil;
  internal static string Encode(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

  public async Task<PreparedPushSubmission> PrepareAsync(PushRecipient device, CancellationToken ct)
  {
    if (!PushConfiguration.Capability(configuration).FcmConfigured) return PreparedPushSubmission.Result(PushOutcome.Unconfigured);
    using var document = JsonDocument.Parse(await File.ReadAllTextAsync(configuration["Push:Fcm:ServiceAccountPath"]!, ct));
    var project = RequiredString(document.RootElement, "project_id");
    if (project.Length is < 1 or > 100 || project.Any(x => !char.IsAsciiLetterOrDigit(x) && x is not ('-' or '_' or '.')))
      return PreparedPushSubmission.Result(PushOutcome.Terminal);
    var token = await Token(document.RootElement, ct);
    var request = new HttpRequestMessage(HttpMethod.Post, $"https://fcm.googleapis.com/v1/projects/{project}/messages:send");
    request.Headers.Authorization = new("Bearer", token);
    request.Content = JsonContent.Create(new { message = new { token = device.Token,
      notification = new { title = "Cozy", body = "You have a new message." },
      android = new { notification = new { channel_id = "cozy_social_private" } } } });
    return new(token => CompleteAsync(http.SendAsync(request, token), token), request);
  }
  private static async Task<PushOutcome> CompleteAsync(Task<HttpResponseMessage> submission, CancellationToken ct)
  {
    using var response = await submission;
    if (response.IsSuccessStatusCode) return PushOutcome.Accepted;
    if ((int)response.StatusCode is 429 or >= 500) return PushOutcome.Retry;
    if ((int)response.StatusCode == 404) return PushOutcome.Expired;
    var body = await response.Content.ReadAsStringAsync(ct);
    return body.Contains("UNREGISTERED", StringComparison.Ordinal) ? PushOutcome.Expired : PushOutcome.Terminal;
  }
  private async Task<string> Token(JsonElement account, CancellationToken ct)
  {
    await _gate.WaitAsync(ct);
    try
    {
      if (_accessToken is not null && DateTimeOffset.UtcNow < _validUntil) return _accessToken;
      var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
      var header = Encode(JsonSerializer.SerializeToUtf8Bytes(new { alg = "RS256", typ = "JWT" }));
      var body = Encode(JsonSerializer.SerializeToUtf8Bytes(new { iss = RequiredString(account, "client_email"),
        scope = "https://www.googleapis.com/auth/firebase.messaging", aud = "https://oauth2.googleapis.com/token", iat = now, exp = now + 3600 }));
      using var rsa = RSA.Create();
      try { rsa.ImportFromPem(RequiredString(account, "private_key")); }
      catch (ArgumentException) { throw new PushProviderException(PushOutcome.Terminal); }
      var unsigned = $"{header}.{body}";
      var signed = $"{unsigned}.{Encode(rsa.SignData(Encoding.ASCII.GetBytes(unsigned), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))}";
      using var response = await http.PostAsync("https://oauth2.googleapis.com/token", new FormUrlEncodedContent(new Dictionary<string, string>
        { ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer", ["assertion"] = signed }), ct);
      if (!response.IsSuccessStatusCode)
        throw new PushProviderException((int)response.StatusCode is 429 or >= 500 ? PushOutcome.Retry : PushOutcome.Terminal);
      using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
      _accessToken = RequiredString(payload.RootElement, "access_token");
      _validUntil = DateTimeOffset.UtcNow.AddMinutes(50);
      return _accessToken;
    }
    finally { _gate.Release(); }
  }

  private static string RequiredString(JsonElement element, string property) =>
    element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) &&
      value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } result
      ? result : throw new PushProviderException(PushOutcome.Terminal);
}
