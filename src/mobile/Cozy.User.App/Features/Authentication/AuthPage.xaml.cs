namespace Cozy.User.App.Features.Authentication;

using System.ComponentModel;
using Cozy.Mobile.Core.Auth;

public partial class AuthPage : ContentPage, IDisposable
{
  private readonly AuthFlowViewModel _viewModel;
  private readonly EventHandler _timerTickHandler;
  private IDispatcherTimer? _countdownTimer;
  private bool _disposed;
  private string _otpSubtitleText = string.Empty;
  private string _developmentCodeText = string.Empty;
  private string _resendCaptionText = string.Empty;
  private string _expiryCaptionText = string.Empty;
  private double _formWidth;

  public AuthPage(AuthFlowViewModel viewModel)
  {
    InitializeComponent();
    _viewModel = viewModel;
    _timerTickHandler = (_, _) => _viewModel.RefreshCountdown();
    BindingContext = _viewModel;
    _viewModel.PropertyChanged += OnViewModelPropertyChanged;
    _viewModel.AcceptedSession += OnAcceptedSession;
    UpdateOtpCopy();
  }

  public event EventHandler<AcceptedSessionEventArgs>? AcceptedSession;

  public double FormWidth => _formWidth;

  protected override void OnSizeAllocated(double width, double height)
  {
    base.OnSizeAllocated(width, height);
    var availableWidth = Math.Min(420, Math.Max(0, width - 48));
    if (_formWidth != availableWidth)
    {
      _formWidth = availableWidth;
      OnPropertyChanged(nameof(FormWidth));
    }
  }

  public string OtpSubtitleText
  {
    get => _otpSubtitleText;
    private set => SetPageProperty(ref _otpSubtitleText, value, nameof(OtpSubtitleText));
  }

  public string DevelopmentCodeText
  {
    get => _developmentCodeText;
    private set
    {
      if (SetPageProperty(ref _developmentCodeText, value, nameof(DevelopmentCodeText)))
      {
        OnPropertyChanged(nameof(HasDevelopmentCode));
      }
    }
  }

  public bool HasDevelopmentCode => !string.IsNullOrWhiteSpace(DevelopmentCodeText);

  public string ResendCaptionText
  {
    get => _resendCaptionText;
    private set
    {
      if (SetPageProperty(ref _resendCaptionText, value, nameof(ResendCaptionText)))
      {
        OnPropertyChanged(nameof(HasResendCaption));
      }
    }
  }

  public bool HasResendCaption => !string.IsNullOrWhiteSpace(ResendCaptionText);

  public string ExpiryCaptionText
  {
    get => _expiryCaptionText;
    private set
    {
      if (SetPageProperty(ref _expiryCaptionText, value, nameof(ExpiryCaptionText)))
      {
        OnPropertyChanged(nameof(HasExpiryCaption));
      }
    }
  }

  public bool HasExpiryCaption => !string.IsNullOrWhiteSpace(ExpiryCaptionText);

  protected override void OnAppearing()
  {
    base.OnAppearing();
    if (_disposed)
    {
      return;
    }

    _viewModel.RefreshCountdown();
    UpdateCountdownTimer();
    UpdateOtpCopy();
  }

  protected override void OnDisappearing()
  {
    StopCountdownTimer();
    base.OnDisappearing();
  }

  protected override bool OnBackButtonPressed()
  {
    if (_viewModel.Stage == AuthStageIdentifier.Identifier)
    {
      return false;
    }

    _ = _viewModel.BackAsync();
    return true;
  }

  private void OnAcceptedSession(object? sender, AcceptedSessionEventArgs args) =>
    AcceptedSession?.Invoke(this, args);

  private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs args)
  {
    if (_disposed)
    {
      return;
    }

    if (args.PropertyName is nameof(AuthFlowViewModel.Stage) or nameof(AuthFlowViewModel.Challenge) or
        nameof(AuthFlowViewModel.ResendSeconds) or nameof(AuthFlowViewModel.ExpirySeconds) or
        nameof(AuthFlowViewModel.CanResend) or nameof(AuthFlowViewModel.PhoneNumber))
    {
      UpdateOtpCopy();
    }

    if (args.PropertyName == nameof(AuthFlowViewModel.Stage))
    {
      UpdateCountdownTimer();
    }
  }

  private void UpdateCountdownTimer()
  {
    if (_viewModel.IsOtpStage && IsLoaded)
    {
      _countdownTimer ??= BuildCountdownTimer();
      if (!_countdownTimer.IsRunning)
      {
        _countdownTimer.Start();
      }
    }
    else
    {
      StopCountdownTimer();
    }
  }

  private IDispatcherTimer BuildCountdownTimer()
  {
    var timer = Dispatcher.CreateTimer();
    timer.Interval = TimeSpan.FromSeconds(1);
    timer.Tick += _timerTickHandler;
    return timer;
  }

  private void StopCountdownTimer()
  {
    if (_countdownTimer is { IsRunning: true } timer)
    {
      timer.Stop();
    }
  }

  private void UpdateOtpCopy()
  {
    if (!_viewModel.IsOtpStage)
    {
      OtpSubtitleText = string.Empty;
      DevelopmentCodeText = string.Empty;
      ResendCaptionText = string.Empty;
      ExpiryCaptionText = string.Empty;
      return;
    }

    var destination = _viewModel.Challenge?.PhoneNumber ?? _viewModel.PhoneNumber;
    OtpSubtitleText = AuthText.Format("auth.subtitle.otp", destination);
    var developmentCode = _viewModel.Challenge?.DevelopmentCode;
    DevelopmentCodeText = string.IsNullOrWhiteSpace(developmentCode)
      ? string.Empty
      : AuthText.Format("auth.caption.development_code", developmentCode);
    ResendCaptionText = _viewModel.CanResend
      ? AuthText.Get("auth.caption.resend_ready")
      : AuthText.Format("auth.caption.resend_in", _viewModel.ResendSeconds);
    ExpiryCaptionText = _viewModel.ExpirySeconds > 0
      ? AuthText.Format("auth.caption.expires_in", _viewModel.ExpirySeconds)
      : string.Empty;
  }

  private bool SetPageProperty(ref string backingField, string value, string propertyName)
  {
    if (string.Equals(backingField, value, StringComparison.Ordinal))
    {
      return false;
    }

    backingField = value;
    OnPropertyChanged(propertyName);
    return true;
  }

  public void Dispose()
  {
    if (_disposed)
    {
      return;
    }

    _disposed = true;
    StopCountdownTimer();
    if (_countdownTimer is not null)
    {
      _countdownTimer.Tick -= _timerTickHandler;
      _countdownTimer = null;
    }

    _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
    _viewModel.AcceptedSession -= OnAcceptedSession;
    _viewModel.Dispose();
  }
}
