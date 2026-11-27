using CommunityToolkit.Mvvm.Input;
namespace Cozy.User.App.Features.Profile;

using System.Globalization;
using System.Resources;
using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Core.Auth;
using Cozy.Mobile.Core.Mvvm;

public sealed class ProfileViewModel : BaseViewModel
{
  private static readonly ResourceManager Strings = new("Cozy.User.App.Features.Authentication.AuthStrings", typeof(ProfileViewModel).Assembly);
  private readonly ICozyApi _api;
  private readonly IAuthStore _authStore;
  private readonly AuthSessionManager _sessionManager;
  private string? _displayName;
  private string? _primaryIdentity;
  private bool _isSignedIn;

  public ProfileViewModel(ICozyApi api, IAuthStore authStore, AuthSessionManager sessionManager)
  {
    _api = api;
    _authStore = authStore;
    _sessionManager = sessionManager;
    LogoutCommand = new AsyncRelayCommand(LogoutAsync);
  }

  public string? DisplayName
  {
    get => _displayName;
    private set
    {
      if (SetProperty(ref _displayName, value))
      {
        OnPropertyChanged(nameof(DisplayNameText));
      }
    }
  }

  public string? PrimaryIdentity
  {
    get => _primaryIdentity;
    private set
    {
      if (SetProperty(ref _primaryIdentity, value))
      {
        OnPropertyChanged(nameof(IdentityText));
      }
    }
  }

  public string DisplayNameText => string.IsNullOrWhiteSpace(DisplayName) ? "Cozy member" : DisplayName;
  public string IdentityText => IsSignedIn
    ? T("auth.profile.identity", PrimaryIdentity ?? DisplayNameText)
    : T("auth.profile.signed_out");
  public string SessionText => IsSignedIn ? T("auth.profile.session") : string.Empty;

  public bool IsSignedIn
  {
    get => _isSignedIn;
    private set
    {
      if (SetProperty(ref _isSignedIn, value))
      {
        OnPropertyChanged(nameof(IsSignedOut));
        OnPropertyChanged(nameof(IdentityText));
        OnPropertyChanged(nameof(SessionText));
      }
    }
  }

  public bool IsSignedOut => !IsSignedIn;

  public AsyncRelayCommand LogoutCommand { get; }

  public override Task OnAppearingAsync() => LoadMeAsync();

  private Task LoadMeAsync() => RunAsync(async () =>
  {
    var token = await _authStore.GetTokenAsync();
    if (string.IsNullOrWhiteSpace(token))
    {
      IsSignedIn = false;
      DisplayName = null;
      PrimaryIdentity = null;
      return;
    }

    var result = await _api.GetMeAsync();

    if (result.HttpStatus == 401)
    {
      await _authStore.ClearIfCurrentAsync(token);
      IsSignedIn = false;
      DisplayName = null;
      PrimaryIdentity = null;
      return;
    }

    if (!result.Success || result.Data is null)
    {
      return;
    }

    DisplayName = result.Data.DisplayName;
    PrimaryIdentity = result.Data.Email ?? result.Data.PhoneNumber ?? result.Data.DisplayName;
    IsSignedIn = true;
  });

  public Task LogoutAsync() => RunAsync(async () =>
  {
    await _sessionManager.LogoutAsync();
    IsSignedIn = false;
    DisplayName = null;
    PrimaryIdentity = null;
  });

  private static string T(string key, params object?[] args)
  {
    var format = Strings.GetString(key, CultureInfo.CurrentUICulture) ?? key;
    return args.Length == 0 ? format : string.Format(CultureInfo.CurrentCulture, format, args);
  }
}
