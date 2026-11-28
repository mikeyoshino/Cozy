namespace Cozy.Mobile.Tests;

using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using Cozy.Contracts.Features.Chat;
using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Core.Auth;
using Cozy.Mobile.Core.Social;
using Cozy.Mobile.Shared.Social;
using Cozy.Mobile.Tests.Fakes;
using Cozy.User.App.Features.Community;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

[Collection("Native social adapters")]
public sealed class SocialFinalReviewTests : IDisposable
{
  private static CancellationToken Ct => TestContext.Current.CancellationToken;
  private static string Root
  {
    get
    {
      var root = new DirectoryInfo(AppContext.BaseDirectory);
      while (root is not null && !File.Exists(Path.Combine(root.FullName, "Cozy.slnx"))) root = root.Parent;
      if (root is null)
      {
        root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "src"))) root = root.Parent;
      }
      return root!.FullName;
    }
  }
  private static string Source(string file) => File.ReadAllText(Path.Combine(Root, "src", "mobile", "Cozy.User.App", "Features", "Community", file));
  private static void PersistPushLease()
  {
    Preferences.Default.Set("cozy.social.installation", Guid.NewGuid().ToString());
    Preferences.Default.Set("cozy.social.installation.revision", 1L);
    SecureStorage.Default.Values["cozy.social.installation.secret"] = new string('s', 48);
  }
  private readonly string _storage = Path.Combine(Root, ".artifacts", "mobile-finalreview-tests", Guid.NewGuid().ToString("N"));
  public SocialFinalReviewTests()
  {
    FileSystem.AppDataDirectory = _storage;
    SecureStorage.Default.Values.Clear(); SecureStorage.Default.Failure = null; Preferences.Default.Values.Clear();
  }
  public void Dispose()
  {
    SecureStorage.Default.Failure = null;
    if (Directory.Exists(_storage)) Directory.Delete(_storage, true);
  }
  private static dynamic Model(string name)
  {
    var type = typeof(SendJournal).Assembly.GetType($"Cozy.Mobile.Core.Social.{name}");
    Assert.NotNull(type);
    return Activator.CreateInstance(type)!;
  }
  private static MessageDto Message(long sequence) => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), sequence,
    DateTimeOffset.Parse("2026-11-27T10:00:00Z"), $"message {sequence}", null);

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Own_ack_does_not_skip_unfetched_intervening_history_or_duplicate_a_racing_fetch(bool fetchFirst)
  {
    dynamic history = Model("ConversationHistoryState");
    var initial = Message(10); var intervening = Message(11); var own = Message(12);
    history.Fetched(new[] { initial });
    if (fetchFirst) history.Fetched(new[] { intervening, own });
    history.Acknowledged(own);
    Assert.Equal(fetchFirst ? 12L : 10L, (long)history.After);
    if (!fetchFirst) history.Fetched(new[] { intervening, own });
    Assert.Equal(12L, (long)history.After);
    var items = (MessageDto[])history.Items;
    Assert.Equal(new[] { initial.Id, intervening.Id, own.Id }, items.Select(x => x.Id));
    Assert.DoesNotContain("_after = Math.Max(_after, saved.Sequence)", Source("ConversationPage.cs"));
    Assert.Contains("_catchup.Acknowledged(saved)", Source("ConversationPage.cs"));
  }

  [Fact]
  public async Task Slow_old_selection_is_cancelled_and_current_selection_is_queued_and_loaded()
  {
    dynamic loader = Model("LatestSelectionLoader");
    var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var rows = new List<string>();
    CancellationToken old = default;
    Func<CancellationToken, Task> first = async token =>
    {
      old = token; started.SetResult(); await release.Task;
      if (!token.IsCancellationRequested) rows.Add("chat");
    };
    Task initial = loader.RunAsync(Ct, first);
    await started.Task.WaitAsync(Ct);
    Func<CancellationToken, Task> second = token => { token.ThrowIfCancellationRequested(); rows.Add("friends"); return Task.CompletedTask; };
    Task current = loader.RunAsync(Ct, second);
    Assert.True(old.IsCancellationRequested);
    release.SetResult();
    await Task.WhenAll(initial, current).WaitAsync(Ct);
    Assert.Equal(new[] { "friends" }, rows);
    Assert.Contains("LatestSelectionLoader", Source("CommunityPage.xaml.cs"));
  }

  [Theory]
  [InlineData("access")]
  [InlineData("io")]
  [InlineData("secure")]
  [InlineData("unsupported")]
  public async Task Expected_secure_storage_failure_is_safe_retryable_and_preserves_ciphertext(string kind)
  {
    var journal = new SendJournal(new MauiSendJournalStorage());
    var account = Guid.NewGuid();
    var draft = await journal.StageAsync(account, Guid.NewGuid(), "kept", null, Ct);
    var path = Path.Combine(_storage, "social-journal", $"{account:N}.bin");
    var original = await File.ReadAllBytesAsync(path, Ct);
    SecureStorage.Default.Failure = kind switch
    {
      "access" => new UnauthorizedAccessException("SECRET path"),
      "io" => new IOException("SECRET path"),
      "unsupported" => new NotSupportedException("SECRET secure storage"),
      _ => new InvalidOperationException("SECRET secure storage")
    };
    var exception = await Record.ExceptionAsync(() => journal.SavedAsync(account, draft.ClientMessageId, Ct));
    Assert.NotNull(exception);
    Assert.Equal("Cozy.Mobile.Core.Social.SendJournalStorageException", exception.GetType().FullName);
    Assert.DoesNotContain("SECRET", exception.Message);
    Assert.Equal(original, await File.ReadAllBytesAsync(path, Ct));
    SecureStorage.Default.Failure = null;
    Assert.Equal(draft.ClientMessageId, Assert.Single(await journal.LoadAsync(account, Ct)).ClientMessageId);
  }

  [Fact]
  public async Task Unknown_storage_programming_fault_propagates_unchanged()
  {
    var fault = new NullReferenceException("bug");
    SecureStorage.Default.Failure = fault;
    Assert.Same(fault, await Record.ExceptionAsync(() => new MauiSendJournalStorage().KeyAsync(Guid.NewGuid(), Ct)));
    Assert.DoesNotContain("catch (InvalidOperationException exception)", Source("SocialUi.cs"));
  }
  [Fact]
  public async Task Missing_secure_key_never_replaces_the_key_for_existing_ciphertext()
  {
    var journal = new SendJournal(new MauiSendJournalStorage());
    var account = Guid.NewGuid();
    await journal.StageAsync(account, Guid.NewGuid(), "recoverable only with original key", null, Ct);
    var path = Path.Combine(_storage, "social-journal", $"{account:N}.bin");
    var original = await File.ReadAllBytesAsync(path, Ct);
    SecureStorage.Default.Values.Clear();
    await Assert.ThrowsAnyAsync<System.Security.Cryptography.CryptographicException>(() => journal.LoadAsync(account, Ct));
    Assert.Empty(SecureStorage.Default.Values);
    Assert.Equal(original, await File.ReadAllBytesAsync(path, Ct));
  }
  [Fact]
  public async Task Locked_ciphertext_file_is_a_retryable_error_not_an_empty_journal()
  {
    var journal = new SendJournal(new MauiSendJournalStorage());
    var account = Guid.NewGuid();
    var draft = await journal.StageAsync(account, Guid.NewGuid(), "keep locked draft", null, Ct);
    var path = Path.Combine(_storage, "social-journal", $"{account:N}.bin");
    var original = await File.ReadAllBytesAsync(path, Ct);
    using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
      await Assert.ThrowsAsync<SendJournalStorageException>(() => journal.LoadAsync(account, Ct));
    Assert.Equal(original, await File.ReadAllBytesAsync(path, Ct));
    Assert.Equal(draft.ClientMessageId, Assert.Single(await journal.LoadAsync(account, Ct)).ClientMessageId);
  }
  [Fact]
  public void Selected_private_upload_is_retained_until_staging_succeeds()
  {
    var source = Source("ConversationPage.cs");
    Assert.Contains("image ??= _pickedImage", source);
    Assert.Contains("_pickedImage = image", source);
    var staged = source.IndexOf("await _journal.StageAsync", StringComparison.Ordinal);
    var cleared = source.IndexOf("_pickedImage = null", staged, StringComparison.Ordinal);
    Assert.True(staged >= 0 && cleared > staged);
  }
  [Fact]
  public void Native_social_capture_uses_real_localized_labels_and_an_explicit_owned_device()
  {
    var source = File.ReadAllText(Path.Combine(Root, "tests", "visual", "native_mobile.py"));
    Assert.Contains("COZY_NATIVE_DEVICE", source);
    Assert.Contains("social_text(\"social.create_night\")", source);
    Assert.DoesNotContain("find(\"Create your night\")", source);
  }
  [Fact]
  public void Completion_signout_handles_typed_cleanup_failure_at_async_void_boundary()
  {
    var source = File.ReadAllText(Path.Combine(Root, "src", "mobile", "Cozy.User.App", "Features", "Authentication", "AuthRootCoordinator.cs"));
    Assert.Contains("catch (SignOutCleanupException)", source);
    Assert.Contains("social.push.cleanup_retry", source);
  }
  [Theory]
  [InlineData(1901, 409, "social.introduction_wait")]
  [InlineData(1902, 422, "social.introduction_text")]
  [InlineData(2002, 409, "social.state.full")]
  [InlineData(2003, 403, "social.party_age_ineligible")]
  public void Social_domain_errors_have_context_correct_localized_messages(int code, int status, string key)
  {
    var type = typeof(SendJournal).Assembly.GetType("Cozy.Mobile.Core.Social.SocialText")!;
    var error = type.GetMethods().FirstOrDefault(x => x.Name == "Error" && x.GetParameters().Length == 2);
    Assert.NotNull(error);
    var translated = (string)error.Invoke(null, [status, code])!;
    var expected = (string)type.GetMethod("Get")!.Invoke(null, [key])!;
    Assert.Equal(expected, translated);
    Assert.NotEqual(key, translated);
  }
  [Fact]
  public void Catchup_requested_by_an_ack_is_queued_behind_inflight_fetch_instead_of_dropped()
  {
    var source = Source("ConversationPage.cs");
    var start = source.IndexOf("private async Task Fetch(", StringComparison.Ordinal);
    var end = source.IndexOf("private void Merge(", start, StringComparison.Ordinal);
    var fetch = source[start..end];
    Assert.DoesNotContain("_fetch.WaitAsync(0", fetch);
    Assert.Contains("await _fetch.WaitAsync(ct)", fetch);
  }
  [Fact]
  public async Task Fetched_own_ack_reconciles_lost_response_journal_but_another_senders_client_id_does_not()
  {
    var journal = new SendJournal(new MauiSendJournalStorage());
    var account = Guid.NewGuid(); var room = Guid.NewGuid();
    var own = await journal.StageAsync(account, room, "saved with lost response", null, Ct);
    var pending = await journal.StageAsync(account, room, "still unsent", null, Ct);
    var method = typeof(SendJournal).GetMethod("ReconcileAsync");
    Assert.NotNull(method);
    var fetched = new[]
    {
      new MessageDto(Guid.NewGuid(), room, account, own.ClientMessageId, 11, DateTimeOffset.UtcNow, own.Text, null),
      new MessageDto(Guid.NewGuid(), room, Guid.NewGuid(), pending.ClientMessageId, 12, DateTimeOffset.UtcNow, "other sender", null)
    };
    await (Task)method.Invoke(journal, [account, room, fetched, Ct])!;
    Assert.Equal(pending.ClientMessageId, Assert.Single(await journal.LoadAsync(account, Ct)).ClientMessageId);
    Assert.Contains("_journal.ReconcileAsync", Source("ConversationPage.cs"));
  }
  [Fact]
  public async Task Push_removal_timeout_is_bounded_and_preserves_retryable_original_identity()
  {
    var store = new InMemoryAuthStore(); await store.SetTokenAsync("timeout-owned-test-token");
    using var session = new SocialSession(store, new Uri("http://127.0.0.1:9"), NullLogger<SocialSession>.Instance);
    session.Activate(Guid.NewGuid(), "timeout-owned-test-token");
    PersistPushLease();
    using var http = new HttpClient(new Handler(async (_, token) => { await Task.Delay(Timeout.InfiniteTimeSpan, token); return Response(200); }))
    { BaseAddress = new Uri("http://owned.invalid") };
    var push = new NativePushCoordinator(new CozyApi(http), session);
    using var auth = new AuthSessionManager(new FakeCozyApi(), store, push);
    await Assert.ThrowsAsync<SignOutCleanupException>(() => auth.LogoutAsync("timeout-owned-test-token").WaitAsync(TimeSpan.FromSeconds(12), Ct));
    Assert.Equal("timeout-owned-test-token", await store.GetTokenAsync());
    Assert.True(push.CleanupPending);
  }

  [Fact]
  public void Revocation_disables_every_composer_path_and_image_work_is_page_and_session_linked()
  {
    var source = Source("ConversationPage.cs");
    Assert.Contains("_accessRevoked", source);
    Assert.Contains("_composer.IsEnabled = _send.IsEnabled = _pick.IsEnabled = false", source);
    Assert.Contains("!CanSend", source);
    Assert.Contains("CancellationTokenSource.CreateLinkedTokenSource(ct, Ct)", source);
    Assert.Contains("Unloaded +=", source);
  }

  [Theory]
  [InlineData(503)]
  [InlineData(403)]
  public async Task Failed_push_removal_keeps_identity_and_can_be_retried(int failure)
  {
    var store = new InMemoryAuthStore(); await store.SetTokenAsync("owned-test-token");
    using var session = new SocialSession(store, new Uri("http://127.0.0.1:9"), NullLogger<SocialSession>.Instance);
    session.Activate(Guid.NewGuid(), "owned-test-token");
    PersistPushLease();
    var status = failure;
    using var http = new HttpClient(new Handler((_, _) => Task.FromResult(Response(status)))) { BaseAddress = new Uri("http://owned.invalid") };
    var push = new NativePushCoordinator(new CozyApi(http), session);
    using var auth = new AuthSessionManager(new FakeCozyApi(), store, push);
    var result = await Record.ExceptionAsync(() => auth.LogoutAsync("owned-test-token"));
    Assert.NotNull(result);
    Assert.Equal("owned-test-token", await store.GetTokenAsync());
    Assert.NotEqual(Guid.Empty, session.AccountId);
    Assert.True((bool)push.GetType().GetProperty("CleanupPending")!.GetValue(push)!);
    status = 200;
    Assert.True(await auth.LogoutAsync("owned-test-token"));
    Assert.Null(await store.GetTokenAsync());
  }

  [Fact]
  public async Task Removal_waits_for_registration_then_prevents_late_reregistration()
  {
    var store = new InMemoryAuthStore(); await store.SetTokenAsync("owned-test-token");
    using var session = new SocialSession(store, new Uri("http://127.0.0.1:9"), NullLogger<SocialSession>.Instance);
    session.Activate(Guid.NewGuid(), "owned-test-token");
    var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var calls = new List<string>();
    using var http = new HttpClient(new Handler(async (request, token) =>
    {
      if (request.Method == HttpMethod.Get) return Response(200, new { fcmConfigured = true, apnsConfigured = true });
      calls.Add(request.Method.Method);
      if (request.Method == HttpMethod.Put) { started.TrySetResult(); await release.Task.WaitAsync(token); }
      return Response(200, request.Method == HttpMethod.Delete ? true : new { });
    })) { BaseAddress = new Uri("http://owned.invalid") };
    var push = new NativePushCoordinator(new CozyApi(http), session);
    var registration = push.TokenAsync("owned-provider-test-token");
    await started.Task.WaitAsync(Ct);
    var removal = push.RemoveAsync();
    await Task.Yield();
    Assert.DoesNotContain("DELETE", calls);
    release.SetResult();
    await Task.WhenAll(registration, removal).WaitAsync(Ct);
    await push.TokenAsync("late-owned-test-token");
    Assert.Equal(new[] { "PUT", "DELETE" }, calls);
  }

  [Fact]
  public async Task Logout_does_not_remove_replacement_accounts_push_lease()
  {
    var store = new InMemoryAuthStore(); await store.SetTokenAsync("old");
    var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    using var auth = new AuthSessionManager(new FakeCozyApi(), store, new Participant(async () => { started.SetResult(); await release.Task; }));
    var logout = auth.LogoutAsync();
    await started.Task.WaitAsync(Ct);
    await store.SetTokenAsync("replacement");
    release.SetResult(); await logout;
    Assert.Equal("replacement", await store.GetTokenAsync());
  }
  [Fact]
  public async Task Logout_passes_original_identity_to_cleanup_even_before_social_session_activation()
  {
    var store = new InMemoryAuthStore(); await store.SetTokenAsync("expected-owned-token");
    var participant = new IdentityParticipant();
    using var auth = new AuthSessionManager(new FakeCozyApi(), store, participant);
    Assert.True(await auth.LogoutAsync("expected-owned-token"));
    Assert.Equal("expected-owned-token", participant.ExpectedToken);
  }
  [Fact]
  public async Task Native_cleanup_removes_installation_when_profile_completion_has_not_activated_social()
  {
    var store = new InMemoryAuthStore(); await store.SetTokenAsync("completion-owned-token");
    using var session = new SocialSession(store, new Uri("http://127.0.0.1:9"), NullLogger<SocialSession>.Instance);
    PersistPushLease();
    var calls = 0;
    using var http = new HttpClient(new Handler((request, _) => { Assert.Equal(HttpMethod.Delete, request.Method); calls++; return Task.FromResult(Response(200)); }))
    { BaseAddress = new Uri("http://owned.invalid") };
    var push = new NativePushCoordinator(new CozyApi(http), session, store);
    using var auth = new AuthSessionManager(new FakeCozyApi(), store, push);
    Assert.True(await auth.LogoutAsync("completion-owned-token"));
    Assert.Equal(1, calls);
    Assert.False(push.CleanupPending);
    Assert.Null(await store.GetTokenAsync());
  }

  [Fact]
  public void Successful_party_creation_does_not_navigate_using_an_already_detached_page()
  {
    var source = Source("CreatePartyPage.cs");
    Assert.DoesNotContain("await Navigation.PopAsync();", source);
    Assert.Contains("navigation.RemovePage(this)", source);
  }

  [Fact]
  public void Friend_sheet_keeps_escape_and_retry_outside_hidden_profile_and_renders_only_real_public_media()
  {
    var source = Source("FriendProfileSheet.cs");
    Assert.DoesNotContain("_body.Children.Add(close)", source);
    Assert.DoesNotContain("_body.Children.Add(Status)", source);
    Assert.Contains("SelfDeclaredAge", source);
    Assert.Contains("AvatarMediaId", source);
    Assert.Contains("Math.Min(9,", source);
    Assert.Contains("SocialText.Get(\"social.retry\")", source);
    Assert.DoesNotContain("ImageAsync(", source);
  }

  [Fact]
  public void Ios_push_entitlement_is_configurable_with_development_and_production_defaults()
  {
    var app = Path.Combine(Root, "src", "mobile", "Cozy.User.App");
    var file = Path.Combine(app, "Platforms", "iOS", "Entitlements.plist");
    Assert.True(File.Exists(file));
    Assert.Contains("aps-environment", File.ReadAllText(file));
    var project = File.ReadAllText(Path.Combine(app, "Cozy.User.App.csproj"));
    Assert.Contains("CodesignEntitlements", project);
    Assert.Contains("CozyApnsEnvironment", project);
    Assert.Contains("production", project);
  }

  [Fact]
  public void Every_social_resource_has_real_Thai_translation_and_runtime_culture_lookup()
  {
    var type = typeof(SendJournal).Assembly.GetType("Cozy.Mobile.Core.Social.SocialText");
    Assert.NotNull(type);
    var get = type.GetMethod("Get")!;
    var original = CultureInfo.CurrentUICulture;
    var resources = Path.Combine(Root, "src", "mobile", "Cozy.Mobile.Core", "Social");
    var englishKeys = System.Xml.Linq.XDocument.Load(Path.Combine(resources, "SocialStrings.resx")).Root!.Elements("data").Select(x => (string)x.Attribute("name")!).ToArray();
    var thaiKeys = System.Xml.Linq.XDocument.Load(Path.Combine(resources, "SocialStrings.th.resx")).Root!.Elements("data").Select(x => (string)x.Attribute("name")!).ToArray();
    Assert.Equal(englishKeys.Order(), thaiKeys.Order());
    try
    {
      foreach (var key in englishKeys)
      {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        var english = (string)get.Invoke(null, [key])!;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("th-TH");
        var thai = (string)get.Invoke(null, [key])!;
        Assert.NotEqual(key, english); Assert.NotEqual(english, thai);
        Assert.Contains(thai, character => character is >= '\u0e00' and <= '\u0e7f');
      }
    }
    finally { CultureInfo.CurrentUICulture = original; }
  }
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task Slow_private_image_is_cancelled_by_page_exit_or_logout_and_late_response_is_never_cached(bool logout)
      {
        var store = new InMemoryAuthStore(); await store.SetTokenAsync("image-owned-test-token");
        using var session = new SocialSession(store, new Uri("http://127.0.0.1:9"), NullLogger<SocialSession>.Instance);
        session.Activate(Guid.NewGuid(), "image-owned-test-token");
        var type = typeof(SendJournal).Assembly.GetType("Cozy.Mobile.Core.Social.SessionImageCache");
        Assert.NotNull(type);
        dynamic cache = Activator.CreateInstance(type, session)!;
        using var page = new CancellationTokenSource();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var response = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken received = default;
        Func<CancellationToken, Task<byte[]>> load = token => { received = token; started.SetResult(); return response.Task; };
        var image = Guid.NewGuid();
        Task<byte[]> request = cache.GetAsync(image, page.Token, Ct, load);
        await started.Task.WaitAsync(Ct);
        if (logout) await store.ClearAsync(); else page.Cancel();
        Assert.True(received.IsCancellationRequested);
        response.SetResult([1, 2, 3]);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
        if (logout) { await store.SetTokenAsync("next-owned-test-token"); session.Activate(Guid.NewGuid(), "next-owned-test-token"); }
        using var newPage = new CancellationTokenSource();
        Func<CancellationToken, Task<byte[]>> fresh = _ => Task.FromResult(new byte[] { 4, 5, 6 });
        Assert.Equal(new byte[] { 4, 5, 6 }, await (Task<byte[]>)cache.GetAsync(image, newPage.Token, Ct, fresh));
        Assert.Contains("_images.GetAsync", Source("ConversationPage.cs"));
      }
  private static HttpResponseMessage Response(int status, object? data = null) => new((HttpStatusCode)status)
  { Content = JsonContent.Create(new { success = status == 200, code = status == 200 ? 0 : 1905, data = data ?? true }) };
  private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> action) : HttpMessageHandler
  { protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => action(request, cancellationToken); }
  private sealed class Participant(Func<Task> action) : ISignOutParticipant { public Task BeforeSignOutAsync() => action(); }
  private sealed class IdentityParticipant : ISignOutParticipant
  {
    public string? ExpectedToken { get; private set; }
    public Task BeforeSignOutAsync() => Task.CompletedTask;
    public Task BeforeSignOutAsync(string expectedToken) { ExpectedToken = expectedToken; return Task.CompletedTask; }
  }
}
