namespace Cozy.User.App.Features.Profile;

using System.Collections.ObjectModel;
using System.Globalization;
using System.Resources;
using CommunityToolkit.Mvvm.Input;
using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Core.Auth;
using Cozy.Mobile.Core.Mvvm;
using Cozy.Mobile.Core.Profiles;

public sealed class ProfileViewModel : BaseViewModel, IDisposable
{
  private static readonly ResourceManager Strings = new("Cozy.User.App.Features.Authentication.AuthStrings", typeof(ProfileViewModel).Assembly);
  private readonly ICozyApi _api;
  private readonly IProfilesApi _profiles;
  private readonly IAuthStore _authStore;
  private readonly AuthSessionManager _sessionManager;
  private readonly ProfileAccountScope _scope;
  private string? _displayName;
  private string? _primaryIdentity;
  private string _bio = "";
  private bool _isSignedIn;
  private bool _isProfileLoaded;
  private bool _needsCompletion;
  private bool _hasAvatarMetadata;
  private bool _hasPhotoMetadata;
  private bool _disposed;
  private long _stateIdentityVersion;

  public ProfileViewModel(ICozyApi api, IProfilesApi profiles, IAuthStore authStore, AuthSessionManager sessionManager)
  {
    _api = api;
    _profiles = profiles;
    _authStore = authStore;
    _sessionManager = sessionManager;
    _scope = new(authStore);
    _scope.Invalidated += OnAccountChanged;
    LogoutCommand = new AsyncRelayCommand(LogoutAsync);
    RetryCommand = new AsyncRelayCommand(LoadMeAsync);
  }

  public string? DisplayName
  {
    get => _displayName;
    private set { if (SetProperty(ref _displayName, value)) OnPropertyChanged(nameof(DisplayNameText)); }
  }
  public string? PrimaryIdentity
  {
    get => _primaryIdentity;
    private set { if (SetProperty(ref _primaryIdentity, value)) OnPropertyChanged(nameof(IdentityText)); }
  }
  public string DisplayNameText => string.IsNullOrWhiteSpace(DisplayName) ? ProfileText.Get("profile.member") : DisplayName;
  public string IdentityText => IsSignedIn ? T("auth.profile.identity", PrimaryIdentity ?? DisplayNameText) : T("auth.profile.signed_out");
  public string SessionText => IsSignedIn ? T("auth.profile.session") : string.Empty;
  public string Bio { get => _bio; private set => SetProperty(ref _bio, value); }
  public ObservableCollection<string> GenreNames { get; } = [];
  public bool IsProfileLoaded { get => _isProfileLoaded; private set => SetProperty(ref _isProfileLoaded, value); }
  public string EditActionText => _needsCompletion ? ProfileText.Complete : ProfileText.Edit;
  public string AvatarText => _hasAvatarMetadata ? ProfileText.AvatarMetadata : ProfileText.NoAvatar;
  public string PhotoStateText => _hasPhotoMetadata ? ProfileText.PhotosMetadata : ProfileText.EmptyPhotos;

  public bool IsSignedIn
  {
    get => _isSignedIn;
    private set
    {
      if (!SetProperty(ref _isSignedIn, value)) return;
      OnPropertyChanged(nameof(IsSignedOut));
      OnPropertyChanged(nameof(IdentityText));
      OnPropertyChanged(nameof(SessionText));
    }
  }
  public bool IsSignedOut => !IsSignedIn;
  public AsyncRelayCommand LogoutCommand { get; }
  public AsyncRelayCommand RetryCommand { get; }
  public override Task OnAppearingAsync() => LoadMeAsync();

  private async Task LoadMeAsync()
  {
    SynchronizeAccount();
    if (_disposed || IsBusy) return;
    var request = _scope.Begin();
    IsBusy = true;
    Error = null;
    try
    {
      if (!await _scope.CaptureTokenAsync(request)) { if (_scope.IsCurrent(request)) ClearState(); return; }
      var identity = await _api.GetMeAsync(request.CancellationToken);
      if (!await _scope.IsCurrentAsync(request)) return;
      if (identity.HttpStatus == 401)
      {
        await _authStore.ClearIfCurrentAsync(request.Token!);
        return;
      }
      if (!identity.Success || identity.Data is null) { Error = ProfileText.Get("profile.error.load"); return; }
      if (!IsProfileLoaded) DisplayName = identity.Data.DisplayName;
      PrimaryIdentity = identity.Data.Email ?? identity.Data.PhoneNumber ?? identity.Data.DisplayName;
      IsSignedIn = true;
      var ownTask = _profiles.GetOwnProfileAsync(request.CancellationToken);
      var genresTask = _api.GetGenresAsync(request.CancellationToken);
      await Task.WhenAll(ownTask, genresTask);
      if (!await _scope.IsCurrentAsync(request)) return;
      var own = await ownTask;
      var genres = await genresTask;
      if (!own.Success || own.Data is null || own.Data.UserId != identity.Data.Id || !genres.Success || genres.Data is null)
      {
        Error = ProfileText.Get("profile.error.load");
        return;
      }
      DisplayName = own.Data.DisplayName;
      Bio = own.Data.Bio;
      GenreNames.Clear();
      foreach (var genre in genres.Data.Genres.Where(genre => own.Data.GenreIds.Contains(genre.Id)).DistinctBy(genre => genre.Id))
        GenreNames.Add(genre.Name);
      _needsCompletion = ProfileCompletionCoordinator.RequiresCompletion(own.Data);
      _hasAvatarMetadata = own.Data.AvatarMediaId.HasValue;
      _hasPhotoMetadata = own.Data.PublicPhotoIds.Length > 0;
      IsProfileLoaded = true;
      NotifyProfileCopy();
    }
    catch (OperationCanceledException) when (request.CancellationToken.IsCancellationRequested) { }
    catch (HttpRequestException)
    {
      if (_scope.IsCurrent(request)) Error = ProfileText.Get("profile.error.network");
    }
    catch (OperationCanceledException)
    {
      if (_scope.IsCurrent(request)) Error = ProfileText.Get("profile.error.timeout");
    }
    catch (AuthStoreException)
    {
      if (_scope.IsCurrent(request)) Error = ProfileText.Get("profile.error.storage");
    }
    finally { if (_scope.IsCurrent(request)) IsBusy = false; }
  }

  public async Task LogoutAsync()
  {
    if (_disposed) return;
    SynchronizeAccount();
    var request = _scope.Begin();
    IsBusy = false;
    try
    {
      if (await _scope.CaptureTokenAsync(request))
        await _sessionManager.LogoutAsync(request.Token!);
    }
    catch (AuthStoreException) { if (_scope.IsCurrent(request)) Error = ProfileText.Get("profile.error.storage"); }
    catch (SignOutCleanupException) { if (_scope.IsCurrent(request)) Error = Cozy.Mobile.Core.Social.SocialText.Get("social.push.cleanup_retry"); }
  }

  public void Deactivate()
  {
    _scope.Cancel();
    ClearState();
  }

  private void OnAccountChanged(object? sender, EventArgs args) => SynchronizeAccount();
  private void SynchronizeAccount()
  {
    var version = _scope.IdentityVersion;
    if (_stateIdentityVersion == version) return;
    ClearState();
    _stateIdentityVersion = version;
  }
  private void ClearState()
  {
    IsBusy = false;
    IsSignedIn = false;
    IsProfileLoaded = false;
    DisplayName = null;
    PrimaryIdentity = null;
    Bio = "";
    GenreNames.Clear();
    _needsCompletion = false;
    _hasAvatarMetadata = false;
    _hasPhotoMetadata = false;
    Error = null;
    NotifyProfileCopy();
  }
  private void NotifyProfileCopy()
  {
    OnPropertyChanged(nameof(EditActionText));
    OnPropertyChanged(nameof(AvatarText));
    OnPropertyChanged(nameof(PhotoStateText));
  }
  private static string T(string key, params object?[] args)
  {
    var format = Strings.GetString(key, CultureInfo.CurrentUICulture) ?? key;
    return args.Length == 0 ? format : string.Format(CultureInfo.CurrentCulture, format, args);
  }
  public void Dispose()
  {
    if (_disposed) return;
    _disposed = true;
    _scope.Invalidated -= OnAccountChanged;
    _scope.Dispose();
    ClearState();
  }
}
