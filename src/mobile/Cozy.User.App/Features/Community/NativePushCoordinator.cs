namespace Cozy.User.App.Features.Community;

using System.Security.Cryptography;
using Cozy.Contracts.Features.Push;
using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Core.Auth;
using Cozy.Mobile.Core.Social;
using Cozy.Mobile.Shared;
#if ANDROID
using Android.Gms.Extensions;
#endif

public sealed class NativePushCoordinator(ISocialApi api, SocialSession session, IAuthStore? auth = null) : ISignOutParticipant
{
  private readonly SemaphoreSlim _gate = new(1, 1);
  private const string InstallationKey = "cozy.social.installation";
  private const string SecretKey = "cozy.social.installation.secret";
  private const string RevisionKey = "cozy.social.installation.revision";
  private const string PendingRemovalKey = "cozy.social.installation.pendingRemoval";
  private string? _token;
  private Guid? _pendingRoom, _pendingAccount;
  private long _removingGeneration = -1;
  public bool CleanupPending { get; private set; }
  public string State { get; private set; } = SocialText.Get("social.push.unconfigured");
  public event Action? Changed;
  public async Task ActivateAsync()
  {
    var generation = session.Generation;
    var ct = session.Lifetime;
    if (!session.Current(generation) || generation == Interlocked.Read(ref _removingGeneration)) return;
    var entered = false;
    try
    {
      await _gate.WaitAsync(ct);
      entered = true;
      if (!session.Current(generation) || generation == Interlocked.Read(ref _removingGeneration)) return;
      await OpenPendingAsync();
      var capability = await api.PushCapabilityAsync(ct);
      if (!session.Current(generation)) return;
      if (!capability.Success || capability.Data is null) { State = SocialText.Get("social.push.capability"); Changed?.Invoke(); return; }
#if ANDROID
      if (!capability.Data.FcmConfigured) { State = SocialText.Get("social.push.fcm"); Changed?.Invoke(); return; }
      var app = Firebase.FirebaseApp.InitializeApp(Android.App.Application.Context);
      if (app is null) { State = SocialText.Get("social.push.firebase"); Changed?.Invoke(); return; }
      var permitted = Android.OS.Build.VERSION.SdkInt < Android.OS.BuildVersionCodes.Tiramisu ||
        await Permissions.CheckStatusAsync<Permissions.PostNotifications>() == PermissionStatus.Granted;
      if (!permitted) { State = SocialText.Get("social.push.permission"); Changed?.Invoke(); return; }
      var task = Firebase.Messaging.FirebaseMessaging.Instance.GetToken();
      var result = await task.AsAsync<Java.Lang.String>();
      _token = result.ToString();
#elif IOS
      if (!capability.Data.ApnsConfigured) { State = SocialText.Get("social.push.apns"); Changed?.Invoke(); return; }
      var granted = await UserNotifications.UNUserNotificationCenter.Current.RequestAuthorizationAsync(
        UserNotifications.UNAuthorizationOptions.Alert | UserNotifications.UNAuthorizationOptions.Sound | UserNotifications.UNAuthorizationOptions.Badge);
      if (!granted.Item1) { State = SocialText.Get("social.push.permission"); Changed?.Invoke(); return; }
      MainThread.BeginInvokeOnMainThread(() => UIKit.UIApplication.SharedApplication.RegisterForRemoteNotifications());
#endif
      if (_token is not null && session.Current(generation) && generation != Interlocked.Read(ref _removingGeneration)) await Register(_token, generation, ct);
      await OpenPendingAsync();
    }
    catch (OperationCanceledException) { }
    catch (HttpRequestException) { State = SocialText.Get("social.push.offline"); Changed?.Invoke(); }
    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or CryptographicException or OverflowException or SendJournalStorageException)
    { State = SocialText.Get("social.push.unavailable"); Changed?.Invoke(); }
#if ANDROID
    catch (Java.Lang.IllegalStateException) { State = SocialText.Get("social.push.unavailable"); Changed?.Invoke(); }
    catch (Java.Lang.SecurityException) { State = SocialText.Get("social.push.unavailable"); Changed?.Invoke(); }
    catch (Android.Gms.Common.Apis.ApiException) { State = SocialText.Get("social.push.unavailable"); Changed?.Invoke(); }
#endif
    finally { if (entered) _gate.Release(); }
  }
  public async Task TokenAsync(string token)
  {
    _token = token;
    if (session.AccountId == Guid.Empty) return;
    await ActivateAsync();
  }
  private async Task Register(string token, long generation, CancellationToken ct)
  {
    var installation = Preferences.Default.Get(InstallationKey, "");
    if (!Guid.TryParse(installation, out var id))
    {
      id = Guid.NewGuid();
      Preferences.Default.Set(InstallationKey, id.ToString("D"));
    }
    var secret = await InstallationSecretAsync(ct);
    if (secret is null)
    {
      if (Preferences.Default.Get(RevisionKey, 0L) > 0) throw new CryptographicException("The original installation proof is unavailable.");
      secret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
      await SaveInstallationSecretAsync(secret, ct);
    }
    ct.ThrowIfCancellationRequested();
    if (!session.Current(generation) || generation == Interlocked.Read(ref _removingGeneration)) return;
    var revision = NextRevision();
    // A new registration supersedes an uncertain removal; late delivery remains older.
    Preferences.Default.Set(PendingRemovalKey, 0L);
    var response = await api.RegisterDeviceAsync(new RegisterPushDevice(id, secret, revision,
#if ANDROID
      "android",
#else
      "ios",
#endif
      token, true), ct).WaitAsync(ct);
    if (!session.Current(generation)) return;
    var registered = response.Success && response.Data is { } device && device.InstallationId == id && device.Revision == revision;
    State = SocialText.Get(registered ? "social.push.enabled" : "social.push.failed");
    if (generation == Interlocked.Read(ref _removingGeneration))
      State = SocialText.Get("social.push.cleanup_retry");
    else if (registered) CleanupPending = false;
    Changed?.Invoke();
  }
  private static long NextRevision()
  {
    var revision = checked(Math.Max(Preferences.Default.Get(RevisionKey, 0L), Preferences.Default.Get(PendingRemovalKey, 0L)) + 1);
    Preferences.Default.Set(RevisionKey, revision);
    return revision;
  }
  private static async Task<string?> InstallationSecretAsync(CancellationToken ct)
  {
    try { return await SecureStorage.Default.GetAsync(SecretKey).WaitAsync(ct); }
    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException)
    { throw new SendJournalStorageException(exception); }
#if ANDROID
    catch (Java.Security.GeneralSecurityException exception) { throw new SendJournalStorageException(exception); }
    catch (Java.Lang.SecurityException exception) { throw new SendJournalStorageException(exception); }
#endif
#if IOS
    catch (Foundation.NSErrorException exception) { throw new SendJournalStorageException(exception); }
#endif
  }
  private static async Task SaveInstallationSecretAsync(string secret, CancellationToken ct)
  {
    try { await SecureStorage.Default.SetAsync(SecretKey, secret).WaitAsync(ct); }
    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException)
    { throw new SendJournalStorageException(exception); }
#if ANDROID
    catch (Java.Security.GeneralSecurityException exception) { throw new SendJournalStorageException(exception); }
    catch (Java.Lang.SecurityException exception) { throw new SendJournalStorageException(exception); }
#endif
#if IOS
    catch (Foundation.NSErrorException exception) { throw new SendJournalStorageException(exception); }
#endif
  }
  public Task RemoveAsync() => RemoveCoreAsync(null);
  private async Task RemoveCoreAsync(string? expectedToken)
  {
    _pendingRoom = _pendingAccount = null;
    var generation = session.Generation;
    Interlocked.Exchange(ref _removingGeneration, generation);
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
    var entered = false;
    CleanupPending = true;
    try
    {
      await _gate.WaitAsync(timeout.Token);
      entered = true;
      if (expectedToken is not null && auth is not null)
      {
        if (await auth.GetTokenAsync().WaitAsync(timeout.Token) != expectedToken) return;
      }
      if (session.Generation != generation) return;
      if (Guid.TryParse(Preferences.Default.Get(InstallationKey, ""), out var id) && Preferences.Default.Get(RevisionKey, 0L) > 0)
      {
        var secret = await InstallationSecretAsync(timeout.Token);
        if (string.IsNullOrWhiteSpace(secret)) throw new SignOutCleanupException();
        var revision = Preferences.Default.Get(PendingRemovalKey, 0L);
        if (revision == 0)
        {
          revision = NextRevision();
          Preferences.Default.Set(PendingRemovalKey, revision);
        }
        timeout.Token.ThrowIfCancellationRequested();
        if (session.Generation != generation) return;
        if (expectedToken is not null && auth is not null &&
            await auth.GetTokenAsync().WaitAsync(timeout.Token) != expectedToken) return;
        var result = await api.RemoveDeviceAsync(id, secret, revision, timeout.Token).WaitAsync(timeout.Token);
        timeout.Token.ThrowIfCancellationRequested();
        if (!result.Success || !result.Data) throw new SignOutCleanupException();
        Preferences.Default.Set(PendingRemovalKey, 0L);
      }
      if (session.Generation != generation) return;
      CleanupPending = false;
      State = SocialText.Get("social.push.removed");
    }
    catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or SignOutCleanupException or
      SendJournalStorageException or AuthStoreException or CryptographicException or OverflowException)
    {
      State = SocialText.Get("social.push.cleanup_retry");
      throw new SignOutCleanupException();
    }
    finally { if (entered) _gate.Release(); Changed?.Invoke(); }
  }
  public Task BeforeSignOutAsync() => RemoveAsync();
  public Task BeforeSignOutAsync(string expectedToken) => RemoveCoreAsync(expectedToken);
  public void Receive(Guid room)
  {
    _pendingRoom = room;
    _pendingAccount = session.AccountId == Guid.Empty ? null : session.AccountId;
    _ = OpenPendingAsync();
  }
  public void ClearDeferred() { _pendingRoom = _pendingAccount = null; }
  private async Task OpenPendingAsync()
  {
    if (_pendingRoom is not { } room || session.AccountId == Guid.Empty || (_pendingAccount is { } owner && owner != session.AccountId)) return;
    var generation = session.Generation;
    try
    {
      var result = await api.ConversationAsync(room, session.Lifetime);
      if (!session.Current(generation)) return;
      if (result.Success && result.Data is { } conversation)
      {
        _pendingRoom = null; _pendingAccount = null;
        await MainThread.InvokeOnMainThreadAsync(async () =>
        {
          if (session.Current(generation) && Shell.Current is { } shell) await shell.Navigation.PushAsync(new ConversationPage(conversation));
        });
        return;
      }
      _pendingRoom = null;
      State = SocialText.Get("social.push.obsolete"); Changed?.Invoke();
    }
    catch (OperationCanceledException) { }
    catch (HttpRequestException) { State = SocialText.Get("social.push.deferred"); Changed?.Invoke(); }
  }
}
