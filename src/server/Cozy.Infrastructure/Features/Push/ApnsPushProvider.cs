namespace Cozy.Infrastructure.Features.Push;

using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cozy.Application.Features.Push;

public sealed class ApnsPushProvider(HttpClient http, IConfiguration config)
{
  public async Task<PreparedPushSubmission> PrepareAsync(PushRecipient device, CancellationToken ct)
  {
    if (!PushConfiguration.Capability(config).ApnsConfigured) return PreparedPushSubmission.Result(PushOutcome.Unconfigured);
    if (device.Token.Length != 64 || device.Token.Any(x => !char.IsAsciiHexDigit(x))) return PreparedPushSubmission.Result(PushOutcome.Terminal);
    var header = FcmPushProvider.Encode(JsonSerializer.SerializeToUtf8Bytes(new { alg = "ES256", kid = config["Push:Apns:KeyId"] }));
    var claims = FcmPushProvider.Encode(JsonSerializer.SerializeToUtf8Bytes(new { iss = config["Push:Apns:TeamId"], iat = DateTimeOffset.UtcNow.ToUnixTimeSeconds() }));
    using var signer = ECDsa.Create();
    var privateKey = await File.ReadAllTextAsync(config["Push:Apns:PrivateKeyPath"]!, ct);
    try { signer.ImportFromPem(privateKey); }
    catch (ArgumentException) { throw new PushProviderException(PushOutcome.Terminal); }
    var unsigned = $"{header}.{claims}";
    var signed = $"{unsigned}.{FcmPushProvider.Encode(signer.SignData(Encoding.ASCII.GetBytes(unsigned), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation))}";
    var sandbox = config.GetValue<bool>("Push:Apns:Sandbox");
    var request = new HttpRequestMessage(HttpMethod.Post, $"https://{(sandbox ? "api.sandbox.push.apple.com" : "api.push.apple.com")}/3/device/{device.Token}")
    { Version = HttpVersion.Version20, VersionPolicy = HttpVersionPolicy.RequestVersionExact };
    request.Headers.Authorization = new("Bearer", signed);
    request.Headers.Add("apns-topic", config["Push:Apns:Topic"]);
    request.Headers.Add("apns-push-type", "alert");
    request.Headers.Add("apns-priority", "10");
    request.Content = JsonContent.Create(new { aps = new { alert = new { title = "Cozy", body = "You have a new message." }, sound = "default" } });
    return new(token => CompleteAsync(http.SendAsync(request, token)), request);
  }
  private static async Task<PushOutcome> CompleteAsync(Task<HttpResponseMessage> submission)
  {
    using var response = await submission;
    return response.IsSuccessStatusCode ? PushOutcome.Accepted : (int)response.StatusCode switch
    { 410 => PushOutcome.Expired, 429 or >= 500 => PushOutcome.Retry, _ => PushOutcome.Terminal };
  }
}
public sealed class SocialPushProvider(FcmPushProvider fcm, ApnsPushProvider apns) : IPushProvider
{
  public Task<PreparedPushSubmission> PrepareAsync(PushRecipient recipient, CancellationToken ct) =>
    recipient.Platform == "android" ? fcm.PrepareAsync(recipient, ct) : apns.PrepareAsync(recipient, ct);
}
