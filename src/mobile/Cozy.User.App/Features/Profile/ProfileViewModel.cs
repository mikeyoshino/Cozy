namespace Cozy.User.App.Features.Profile;

using Cozy.Contracts.Features.Identity.VerifyOtp;
using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Core.Auth;
using Cozy.Mobile.Core.Mvvm;

public sealed class ProfileViewModel : BaseViewModel
{
  private readonly ICozyApi _api;
  private readonly IAuthStore _authStore;
  private string _phoneNumber = "+66811111111";
  private string? _displayName;
  private bool _isSignedIn;

  public ProfileViewModel(ICozyApi api, IAuthStore authStore)
  {
    _api = api;
    _authStore = authStore;
    SignInCommand = new AsyncCommand(SignInAsync);
  }

  public string PhoneNumber
  {
    get => _phoneNumber;
    set => SetProperty(ref _phoneNumber, value);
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

  /// <summary>The name shown under the avatar, with a friendly fallback while signed out.</summary>
  public string DisplayNameText => string.IsNullOrWhiteSpace(DisplayName) ? "ผู้ใช้ Cozy" : DisplayName;

  public bool IsSignedIn
  {
    get => _isSignedIn;
    private set
    {
      if (SetProperty(ref _isSignedIn, value))
      {
        OnPropertyChanged(nameof(IsSignedOut));
      }
    }
  }

  public bool IsSignedOut => !IsSignedIn;

  public AsyncCommand SignInCommand { get; }

  public override Task OnAppearingAsync() => IsSignedIn ? Task.CompletedTask : LoadMeAsync();

  private Task LoadMeAsync() => RunAsync(async () =>
  {
    var result = await _api.GetMeAsync();

    if (!result.Success || result.Data is null)
    {
      return;
    }

    DisplayName = result.Data.DisplayName;
    IsSignedIn = true;
  });

  private Task SignInAsync() => RunAsync(async () =>
  {
    var result = await _api.VerifyOtpAsync(new VerifyOtpCommand(PhoneNumber, "123456", null));

    if (!result.Success || result.Data is null)
    {
      Error = result.Message ?? "เข้าสู่ระบบไม่สำเร็จ";
      return;
    }

    await _authStore.SetTokenAsync(result.Data.AccessToken);
    DisplayName = result.Data.User.DisplayName;
    IsSignedIn = true;
  });
}
