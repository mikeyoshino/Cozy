namespace Cozy.Mobile.Tests;

using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cozy.Contracts.Features.Parties;
using Cozy.Contracts.Features.Parties.CreateParty;
using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Core.Auth;
using Cozy.Mobile.Core.Social;
using Cozy.Mobile.Tests.Fakes;
using Cozy.User.App.Features.Community;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

[Collection("Native social adapters")]
public sealed class ClientContractFinalTests : IDisposable
{
  private static CancellationToken Ct => TestContext.Current.CancellationToken;
  private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
  private const string Installation = "cozy.social.installation";
  private const string Secret = "cozy.social.installation.secret";
  private const string Revision = "cozy.social.installation.revision";
  private const string PendingRemoval = "cozy.social.installation.pendingRemoval";
  private readonly InMemoryAuthStore _auth = new();
  private readonly SocialSession _session;
  public ClientContractFinalTests()
  {
    SecureStorage.Default.Values.Clear();
    SecureStorage.Default.Failure = null;
    Preferences.Default.Values.Clear();
    _session = new SocialSession(_auth, new Uri("http://127.0.0.1:9"), NullLogger<SocialSession>.Instance);
    _session.Activate(Guid.NewGuid(), "original-account");
  }
  public void Dispose() { _session.Dispose(); SecureStorage.Default.Failure = null; }
  private static Guid Lease(long revision = 9007199254740993)
  {
    var id = Guid.NewGuid();
    Preferences.Default.Set(Installation, id.ToString("D"));
    Preferences.Default.Set(Revision, revision);
    SecureStorage.Default.Values[Secret] = "owned-installation-proof";
    return id;
  }
  private static HttpClient Client(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) =>
    new(new Handler(send)) { BaseAddress = new Uri("http://owned.invalid/") };
  private static HttpResponseMessage Response(object? data = null, bool success = true, int status = 200) =>
    new((HttpStatusCode)status) { Content = JsonContent.Create(new { success, code = success ? 0 : 503, data }) };
  private static async Task<JsonElement> Body(HttpRequestMessage request, CancellationToken ct)
  {
    Assert.NotNull(request.Content);
    Assert.Equal("application/json", request.Content.Headers.ContentType?.MediaType);
    using var json = JsonDocument.Parse(await request.Content.ReadAsStringAsync(ct));
    return json.RootElement.Clone();
  }
  [Fact]
  public async Task Public_photo_retry_calls_the_owner_scoped_route_with_the_loaded_version()
  {
    var method = typeof(ISocialApi).GetMethod("RetryProfilePhotoAsync");
    Assert.NotNull(method);
    var id = Guid.NewGuid();
    using var http = Client(async (request, ct) =>
    {
      Assert.Equal(HttpMethod.Post, request.Method);
      Assert.Equal($"/api/v1/profiles/me/photos/{id:D}/retry", request.RequestUri!.AbsolutePath);
      var body = await Body(request, ct);
      Assert.Equal(12L, body.GetProperty("expectedVersion").GetInt64());
      return new HttpResponseMessage(HttpStatusCode.NoContent);
    });
    var result = await (Task<ApiResult<bool>>)method.Invoke(new CozyApi(http), [id, 12L, Ct])!;
    Assert.True(result.Success);
    Assert.True(result.Data);
  }

  [Fact]
  public async Task Push_DELETE_sends_exact_proof_and_strictly_newer_persisted_long_revision()
  {
    const long previous = 9007199254740993;
    var id = Lease(previous);
    using var http = Client(async (request, ct) =>
    {
      Assert.Equal(HttpMethod.Delete, request.Method);
      Assert.Equal($"/api/v1/push/devices/{id:D}", request.RequestUri!.AbsolutePath);
      var body = await Body(request, ct);
      Assert.Equal(new[] { "installationSecret", "revision" }, body.EnumerateObject().Select(x => x.Name).Order());
      Assert.Equal("owned-installation-proof", body.GetProperty("installationSecret").GetString());
      Assert.Equal(previous + 1, body.GetProperty("revision").GetInt64());
      Assert.Equal(previous + 1, Preferences.Default.Get(Revision, 0L));
      Assert.Equal(previous + 1, Preferences.Default.Get(PendingRemoval, 0L));
      return Response(true);
    });
    var push = new NativePushCoordinator(new CozyApi(http), _session);
    await push.RemoveAsync();
    Assert.False(push.CleanupPending);
    Assert.Equal(0L, Preferences.Default.Get(PendingRemoval, 0L));
    Assert.Equal("owned-installation-proof", SecureStorage.Default.Values[Secret]);
  }
  [Fact]
  public async Task Push_uncertain_retry_after_restart_reuses_revision_and_secret_then_new_account_registers_higher()
  {
    Lease(10);
    var requests = new List<(string Method, long Revision, string Proof)>();
    var loseReply = true;
    using var http = Client(async (request, ct) =>
    {
      if (request.Method == HttpMethod.Get) return Response(new { fcmConfigured = true, apnsConfigured = true });
      var body = await Body(request, ct);
      var revision = body.GetProperty("revision").GetInt64();
      var proof = body.GetProperty("installationSecret").GetString()!;
      requests.Add((request.Method.Method, revision, proof));
      Assert.True(Preferences.Default.Get(Revision, 0L) >= revision);
      if (loseReply) throw new HttpRequestException("uncertain delivery");
      return request.Method == HttpMethod.Delete ? Response(true) :
        Response(new { installationId = Preferences.Default.Get(Installation, ""), revision, platform = "ios" });
    });
    await Assert.ThrowsAsync<SignOutCleanupException>(() => new NativePushCoordinator(new CozyApi(http), _session).RemoveAsync());
    Assert.Equal(11L, Preferences.Default.Get(PendingRemoval, 0L));
    loseReply = false;
    var restarted = new NativePushCoordinator(new CozyApi(http), _session);
    await restarted.RemoveAsync();
    _session.Activate(Guid.NewGuid(), "intentional-replacement");
    await restarted.TokenAsync("owned-provider-token-not-persisted");
    Assert.Equal(new[] { ("DELETE", 11L, "owned-installation-proof"), ("DELETE", 11L, "owned-installation-proof"),
      ("PUT", 12L, "owned-installation-proof") }, requests);
    Assert.False(restarted.CleanupPending);
    Assert.DoesNotContain(Preferences.Default.Values.Values, x => Equals(x, "owned-provider-token-not-persisted"));
    Assert.DoesNotContain(SecureStorage.Default.Values.Values, x => Equals(x, "owned-provider-token-not-persisted"));
  }
  [Theory]
  [InlineData(true, false)]
  [InlineData(false, true)]
  public async Task Push_nonpositive_ack_preserves_auth_proof_and_pending_revision(bool success, bool data)
  {
    Lease(7);
    await _auth.SetTokenAsync("original-account");
    _session.Activate(Guid.NewGuid(), "original-account");
    using var http = Client((_, _) => Task.FromResult(Response(data, success)));
    var push = new NativePushCoordinator(new CozyApi(http), _session);
    using var auth = new AuthSessionManager(new FakeCozyApi(), _auth, push);
    await Assert.ThrowsAsync<SignOutCleanupException>(() => auth.LogoutAsync("original-account"));
    Assert.Equal("original-account", await _auth.GetTokenAsync());
    Assert.True(push.CleanupPending);
    Assert.Equal(8L, Preferences.Default.Get(PendingRemoval, 0L));
    Assert.Equal("owned-installation-proof", SecureStorage.Default.Values[Secret]);
  }
  [Fact]
  public async Task Push_registration_and_removal_are_serialized_with_increasing_revisions()
  {
    Lease(30);
    var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var calls = new List<(string Method, long Revision)>();
    using var http = Client(async (request, ct) =>
    {
      if (request.Method == HttpMethod.Get) return Response(new { fcmConfigured = true, apnsConfigured = true });
      var body = await Body(request, ct);
      var revision = body.GetProperty("revision").GetInt64();
      calls.Add((request.Method.Method, revision));
      if (request.Method == HttpMethod.Put) { started.SetResult(); await release.Task.WaitAsync(ct); }
      return request.Method == HttpMethod.Delete ? Response(true) :
        Response(new { installationId = Preferences.Default.Get(Installation, ""), revision, platform = "ios" });
    });
    var push = new NativePushCoordinator(new CozyApi(http), _session);
    var registration = push.TokenAsync("owned-provider-token");
    await started.Task.WaitAsync(Ct);
    var removal = push.RemoveAsync();
    Assert.Equal(new[] { ("PUT", 31L) }, calls);
    release.SetResult();
    await Task.WhenAll(registration, removal).WaitAsync(Ct);
    await push.TokenAsync("late-provider-token");
    Assert.Equal(new[] { ("PUT", 31L), ("DELETE", 32L) }, calls);
  }
  [Fact]
  public async Task Push_missing_proof_is_actionable_and_never_replaced_or_sent()
  {
    Lease(3);
    SecureStorage.Default.Values.Clear();
    var calls = 0;
    using var http = Client((_, _) => { calls++; return Task.FromResult(Response(true)); });
    var push = new NativePushCoordinator(new CozyApi(http), _session);
    await Assert.ThrowsAsync<SignOutCleanupException>(() => push.RemoveAsync());
    Assert.True(push.CleanupPending);
    Assert.Equal(0, calls);
    Assert.Empty(SecureStorage.Default.Values);
    Assert.Equal(3L, Preferences.Default.Get(Revision, 0L));
  }
  [Fact]
  public async Task Push_unconfigured_installation_does_not_prevent_logout_even_before_social_activation()
  {
    _session.Stop();
    await _auth.SetTokenAsync("unconfigured-account");
    using var http = Client((_, _) => throw new Xunit.Sdk.XunitException("Unconfigured push must not send DELETE."));
    var push = new NativePushCoordinator(new CozyApi(http), _session);
    using var auth = new AuthSessionManager(new FakeCozyApi(), _auth, push);
    Assert.True(await auth.LogoutAsync("unconfigured-account"));
    Assert.False(push.CleanupPending);
    Assert.Null(await _auth.GetTokenAsync());
  }
  [Fact]
  public async Task Push_cleanup_is_bounded_to_eight_seconds_even_when_delivery_ignores_cancellation()
  {
    Lease(40);
    var finish = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
    using var http = Client((_, _) => finish.Task);
    var push = new NativePushCoordinator(new CozyApi(http), _session);
    var started = System.Diagnostics.Stopwatch.StartNew();
    try
    {
      await Assert.ThrowsAsync<SignOutCleanupException>(() => push.RemoveAsync().WaitAsync(TimeSpan.FromSeconds(11), Ct));
      Assert.InRange(started.Elapsed.TotalSeconds, 7, 10.5);
      Assert.Equal(41L, Preferences.Default.Get(PendingRemoval, 0L));
      Assert.True(push.CleanupPending);
    }
    finally { finish.TrySetResult(Response(true)); }
  }
  [Fact]
  public async Task Push_checked_revision_overflow_is_safe_cleanup_failure_without_send()
  {
    Lease(long.MaxValue);
    using var http = Client((_, _) => throw new Xunit.Sdk.XunitException("Overflow must not send DELETE."));
    var push = new NativePushCoordinator(new CozyApi(http), _session);
    await Assert.ThrowsAsync<SignOutCleanupException>(() => push.RemoveAsync());
    Assert.Equal(long.MaxValue, Preferences.Default.Get(Revision, 0L));
    Assert.Equal(0L, Preferences.Default.Get(PendingRemoval, 0L));
  }

  private static CreatePartyCommand Party(string name = "Tonight") => new(name, null, "Thonglor", new DateOnly(2026, 12, 1),
    new TimeOnly(20, 30), null, null, (long)int.MaxValue + 12, 20, null, "Asia/Bangkok");
  private static dynamic Journal(ISendJournalStorage storage)
  {
    var type = typeof(SendJournal).Assembly.GetType("Cozy.Mobile.Core.Social.PartyCreationJournal");
    Assert.NotNull(type);
    return Activator.CreateInstance(type, storage)!;
  }
  [Fact]
  public async Task Party_HTTP_retry_after_restart_reuses_account_nonce_persisted_before_create()
  {
    var storage = new JournalStorage();
    var account = Guid.NewGuid();
    var attempts = new List<Guid>();
    using var http = Client(async (request, ct) =>
    {
      Assert.Equal(HttpMethod.Post, request.Method);
      Assert.Equal("/api/v1/parties", request.RequestUri!.AbsolutePath);
      Assert.NotEmpty(storage.Bytes);
      var persisted = (CreatePartyCommand)await Journal(storage).PrepareAsync(account, Party(), ct);
      var body = await Body(request, ct);
      var nonce = body.GetProperty("clientCreationId").GetGuid();
      Assert.Equal(persisted.ClientCreationId, nonce);
      Assert.NotEqual(Guid.Empty, nonce);
      Assert.Equal("2026-12-01", body.GetProperty("date").GetString());
      Assert.Equal("20:30:00", body.GetProperty("time").GetString());
      Assert.Equal((long)int.MaxValue + 12, body.GetProperty("capacity").GetInt64());
      Assert.Equal(20, body.GetProperty("minimumAge").GetInt32());
      Assert.Equal(JsonValueKind.Null, body.GetProperty("maximumAge").ValueKind);
      attempts.Add(nonce);
      if (attempts.Count == 1) throw new HttpRequestException("reply lost after commit");
      return Response(new PartyDto(Guid.NewGuid(), account, Guid.NewGuid(), "Tonight", null, "Thonglor",
        DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(3), "Asia/Bangkok", (long)int.MaxValue + 12, 1, 20, null, "Open", "Approved", 1));
    });
    var api = new CozyApi(http);
    var first = (CreatePartyCommand)await Journal(storage).PrepareAsync(account, Party(), Ct);
    await Assert.ThrowsAsync<HttpRequestException>(() => api.CreatePartyAsync(first, Ct));
    var retry = (CreatePartyCommand)await Journal(storage).PrepareAsync(account, Party(), Ct);
    var response = await api.CreatePartyAsync(retry, Ct);
    Assert.True(response.Success);
    Assert.NotNull(response.Data);
    Assert.Equal(first.ClientCreationId, retry.ClientCreationId);
    Assert.Equal(new[] { first.ClientCreationId!.Value, first.ClientCreationId.Value }, attempts);
    Assert.DoesNotContain("Tonight", Encoding.UTF8.GetString(storage.Bytes[account]));
  }
  [Fact]
  public async Task Party_changed_payload_is_new_attempt_and_accounts_are_isolated()
  {
    var storage = new JournalStorage();
    dynamic journal = Journal(storage);
    var account = Guid.NewGuid(); var other = Guid.NewGuid();
    var first = (CreatePartyCommand)await journal.PrepareAsync(account, Party(), Ct);
    var same = (CreatePartyCommand)await journal.PrepareAsync(account, Party(), Ct);
    var changed = (CreatePartyCommand)await journal.PrepareAsync(account, Party("Edited"), Ct);
    var switched = (CreatePartyCommand)await journal.PrepareAsync(other, Party("Edited"), Ct);
    var returned = (CreatePartyCommand)await Journal(storage).PrepareAsync(account, Party("Edited"), Ct);
    Assert.Equal(first.ClientCreationId, same.ClientCreationId);
    Assert.NotEqual(first.ClientCreationId, changed.ClientCreationId);
    Assert.NotEqual(changed.ClientCreationId, switched.ClientCreationId);
    Assert.Equal(changed.ClientCreationId, returned.ClientCreationId);
    await Assert.ThrowsAnyAsync<CryptographicException>(async () =>
      await Task.FromResult(SendJournalCipher.Open(other, storage.Key, storage.Bytes[account])));
  }
  [Fact]
  public async Task Party_failed_persistence_prevents_create_and_keeps_original_attempt()
  {
    var storage = new JournalStorage();
    var account = Guid.NewGuid();
    dynamic journal = Journal(storage);
    var original = (CreatePartyCommand)await journal.PrepareAsync(account, Party(), Ct);
    var ciphertext = storage.Bytes[account].ToArray();
    storage.FailWrite = true;
    await Assert.ThrowsAsync<IOException>(async () => await journal.PrepareAsync(account, Party("Edited"), Ct));
    Assert.Equal(ciphertext, storage.Bytes[account]);
    storage.FailWrite = false;
    var retry = (CreatePartyCommand)await Journal(storage).PrepareAsync(account, Party(), Ct);
    Assert.Equal(original.ClientCreationId, retry.ClientCreationId);
  }
  [Fact]
  public async Task Party_stale_success_cannot_clear_new_attempt_and_positive_success_allows_new_nonce()
  {
    var storage = new JournalStorage(); var account = Guid.NewGuid();
    dynamic journal = Journal(storage);
    var old = (CreatePartyCommand)await journal.PrepareAsync(account, Party(), Ct);
    var edited = (CreatePartyCommand)await journal.PrepareAsync(account, Party("Edited"), Ct);
    await journal.ConfirmedAsync(account, old.ClientCreationId!.Value, Ct);
    var retained = (CreatePartyCommand)await Journal(storage).PrepareAsync(account, Party("Edited"), Ct);
    Assert.Equal(edited.ClientCreationId, retained.ClientCreationId);
    await journal.ConfirmedAsync(account, edited.ClientCreationId!.Value, Ct);
    var next = (CreatePartyCommand)await Journal(storage).PrepareAsync(account, Party("Edited"), Ct);
    Assert.NotEqual(edited.ClientCreationId, next.ClientCreationId);
  }
  [Fact]
  public void Party_page_stages_nonce_before_transport_and_keeps_existing_form()
  {
    var root = new DirectoryInfo(AppContext.BaseDirectory);
    while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "src"))) root = root.Parent;
    Assert.NotNull(root);
    var source = File.ReadAllText(Path.Combine(root.FullName, "src", "mobile", "Cozy.User.App", "Features", "Community", "CreatePartyPage.cs"));
    var prepare = source.IndexOf("CreationJournal.PrepareAsync", StringComparison.Ordinal);
    var create = source.IndexOf("Api.CreatePartyAsync", StringComparison.Ordinal);
    Assert.True(prepare >= 0 && create > prepare);
    Assert.Contains("CreationJournal.ConfirmedAsync", source);
    Assert.Contains("SecureStorage.Default.SetAsync", source);
    Assert.Contains("SendJournalCipher", File.ReadAllText(Path.Combine(root.FullName, "src", "mobile", "Cozy.Mobile.Core", "Social", "PartyCreationJournal.cs")));
    Assert.Contains("min < 20", source);
    Assert.Contains("TimeOnly.FromTimeSpan(time)", source);
    Assert.Contains("SocialUi.Surface", source);
  }
  private sealed class JournalStorage : ISendJournalStorage
  {
    public byte[] Key { get; } = RandomNumberGenerator.GetBytes(32);
    public Dictionary<Guid, byte[]> Bytes { get; } = [];
    public bool FailWrite { get; set; }
    public Task<byte[]> KeyAsync(Guid account, CancellationToken ct) => Task.FromResult(Key);
    public Task<byte[]?> ReadAsync(Guid account, CancellationToken ct) => Task.FromResult(Bytes.GetValueOrDefault(account));
    public Task WriteAsync(Guid account, byte[] ciphertext, CancellationToken ct)
    {
      if (FailWrite) throw new IOException("owned test write failure");
      Bytes[account] = ciphertext;
      return Task.CompletedTask;
    }
  }
  private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
  {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => send(request, cancellationToken);
  }
}
