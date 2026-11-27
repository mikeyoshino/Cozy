using CommunityToolkit.Mvvm.Input;

namespace Cozy.Mobile.Core.Auth;

using System.Text.RegularExpressions;
using Cozy.Contracts.Features.Identity;
using Cozy.Contracts.Features.Identity.Authentication;
using Cozy.Contracts.Features.Identity.VerifyOtp;
using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Core.Mvvm;

/// <summary>Identifier-first authentication flow state for future MAUI auth screens.</summary>
public sealed class AuthFlowViewModel : BaseViewModel, IDisposable
{
  private static readonly Regex OtpCodeRegex = new(@"\A[0-9]{6}\z", RegexOptions.Compiled);
  private readonly ICozyApi _api;
  private readonly AuthSessionManager _sessionManager;
  private readonly Func<string, string> _translate;
  private readonly TimeProvider _timeProvider;
  private readonly object _operationGate = new();
  private readonly Dictionary<string, string> _fieldErrors = new(StringComparer.Ordinal);
  private CancellationTokenSource? _inflight;
  private int _stageVersion;
  private string _identifier = string.Empty;
  private string _email = string.Empty;
  private string _phoneNumber = string.Empty;
  private string _password = string.Empty;
  private string _otpCode = string.Empty;
  private AuthChallenge? _challenge;
  private AuthStageIdentifier _stage = AuthStageIdentifier.Identifier;
  private ChallengeTerminalState _challengeTerminalState;
  private long _challengeTimestamp;
  private int _resendSeconds;
  private int _expirySeconds;
  private bool _canResend;

  public AuthFlowViewModel(
    ICozyApi api,
    AuthSessionManager sessionManager,
    Func<string, string> translate,
    TimeProvider? timeProvider = null)
  {
    _api = api;
    _sessionManager = sessionManager;
    _translate = translate ?? (static key => key);
    _timeProvider = timeProvider ?? TimeProvider.System;

    ContinueCommand = new AsyncRelayCommand(() => ContinueAsync(), () => CanContinue);
    SubmitPasswordCommand = new AsyncRelayCommand(() => SubmitPasswordAsync(), () => CanSubmitPassword);
    RegisterEmailCommand = new AsyncRelayCommand(() => RegisterEmailAsync(), () => CanRegisterEmail);
    RequestSignupOtpCommand = new AsyncRelayCommand(() => RequestSignupOtpAsync(), () => CanRequestSignupOtp);
    VerifyOtpCommand = new AsyncRelayCommand(() => VerifyOtpAsync(), () => CanVerifyOtp);
    ResendOtpCommand = new AsyncRelayCommand(() => ResendOtpAsync(), () => CanResendOtp);
    ChangeIdentifierCommand = new AsyncRelayCommand(() => ChangeIdentifierAsync(), () => CanChangeIdentifier);
    BackCommand = new AsyncRelayCommand(() => BackAsync(), () => CanBack);
    ChooseSignupMethodCommand = new AsyncRelayCommand<AuthStageIdentifier>(ChooseSignupMethodAsync,
      stage => CanChooseSignupMethod && stage is AuthStageIdentifier.SignupEmail or AuthStageIdentifier.SignupPhone);
  }

  public event EventHandler<AcceptedSessionEventArgs>? AcceptedSession;

  public IAsyncRelayCommand ContinueCommand { get; }
  public IAsyncRelayCommand SubmitPasswordCommand { get; }
  public IAsyncRelayCommand RegisterEmailCommand { get; }
  public IAsyncRelayCommand RequestSignupOtpCommand { get; }
  public IAsyncRelayCommand VerifyOtpCommand { get; }
  public IAsyncRelayCommand ResendOtpCommand { get; }
  public IAsyncRelayCommand ChangeIdentifierCommand { get; }
  public IAsyncRelayCommand BackCommand { get; }
  public IAsyncRelayCommand<AuthStageIdentifier> ChooseSignupMethodCommand { get; }
  public IAsyncRelayCommand Continue => ContinueCommand;
  public IAsyncRelayCommand SubmitPassword => SubmitPasswordCommand;
  public IAsyncRelayCommand RegisterEmail => RegisterEmailCommand;
  public IAsyncRelayCommand RequestSignupOtp => RequestSignupOtpCommand;
  public IAsyncRelayCommand VerifyOtp => VerifyOtpCommand;
  public IAsyncRelayCommand ResendOtp => ResendOtpCommand;
  public IAsyncRelayCommand ChangeIdentifier => ChangeIdentifierCommand;
  public IAsyncRelayCommand Back => BackCommand;
  public IAsyncRelayCommand<AuthStageIdentifier> ChooseSignupMethod => ChooseSignupMethodCommand;

  public string Identifier
  {
    get => _identifier;
    set => SetProperty(ref _identifier, value);
  }

  public string Email
  {
    get => _email;
    set => SetProperty(ref _email, value);
  }

  public string PhoneNumber
  {
    get => _phoneNumber;
    set => SetProperty(ref _phoneNumber, value);
  }

  public string Password
  {
    get => _password;
    set => SetProperty(ref _password, value);
  }

  public string OtpCode
  {
    get => _otpCode;
    set => SetProperty(ref _otpCode, value);
  }

  public AuthChallenge? Challenge
  {
    get => _challenge;
    private set
    {
      if (SetProperty(ref _challenge, value))
      {
        _challengeTerminalState = ChallengeTerminalState.None;
        _challengeTimestamp = value is null ? 0 : _timeProvider.GetTimestamp();
        RefreshCountdown();
      }
    }
  }

  public AuthStageIdentifier Stage
  {
    get => _stage;
    private set => SetProperty(ref _stage, value);
  }

  public IReadOnlyDictionary<string, string> FieldErrors => _fieldErrors;
  public string? IdentifierError => TryReadFieldError("Identifier");
  public string? EmailError => TryReadFieldError("Email");
  public string? PhoneNumberError => TryReadFieldError("PhoneNumber");
  public string? PasswordError => TryReadFieldError("Password");
  public string? OtpError => TryReadFieldError("OtpCode");

  public int ResendSeconds
  {
    get => _resendSeconds;
    private set => SetProperty(ref _resendSeconds, value);
  }

  public int ExpirySeconds
  {
    get => _expirySeconds;
    private set => SetProperty(ref _expirySeconds, value);
  }

  public bool CanResend
  {
    get => _canResend;
    private set => SetProperty(ref _canResend, value);
  }

  public bool CanContinue => Stage == AuthStageIdentifier.Identifier && IsNotBusy;
  public bool IsIdentifierStage => Stage == AuthStageIdentifier.Identifier;
  public bool IsEmailPasswordStage => Stage == AuthStageIdentifier.EmailPassword;
  public bool IsSignupEmailStage => Stage == AuthStageIdentifier.SignupEmail;
  public bool IsSignupPhoneStage => Stage == AuthStageIdentifier.SignupPhone;
  public bool IsOtpStage => Stage == AuthStageIdentifier.Otp;
  public bool CanSubmitPassword => Stage == AuthStageIdentifier.EmailPassword && IsNotBusy;
  public bool CanRegisterEmail => Stage == AuthStageIdentifier.SignupEmail && IsNotBusy;
  public bool CanRequestSignupOtp => Stage == AuthStageIdentifier.SignupPhone && IsNotBusy;
  public bool CanVerifyOtp => Stage == AuthStageIdentifier.Otp && IsNotBusy && Challenge is not null && !IsChallengeTerminal;
  public bool CanResendOtp => Stage == AuthStageIdentifier.Otp && IsNotBusy && Challenge is not null && CanResend;
  public bool CanChangeIdentifier => IsNotBusy && Stage != AuthStageIdentifier.Identifier;
  public bool CanBack => Stage != AuthStageIdentifier.Identifier;
  public bool CanChooseSignupMethod =>
    Stage is AuthStageIdentifier.Identifier or AuthStageIdentifier.EmailPassword or AuthStageIdentifier.SignupEmail or AuthStageIdentifier.SignupPhone;
  private bool IsChallengeTerminal => _challengeTerminalState != ChallengeTerminalState.None;

  public async Task ContinueAsync(CancellationToken cancellationToken = default)
  {
    if (Stage != AuthStageIdentifier.Identifier || !TryBeginOperation(cancellationToken, out var operation))
    {
      return;
    }

    ClearAllErrors();
    try
    {
      switch (AuthInputRules.ClassifyIdentifier(Identifier))
      {
        case AuthIdentifierKind.Invalid:
          SetFieldError("Identifier", "auth.error.identifier.invalid");
          return;

        case AuthIdentifierKind.Email:
          Email = Identifier;
          SetStage(AuthStageIdentifier.EmailPassword, clearChallenge: true, clearOtp: true, clearPassword: true);
          return;

        case AuthIdentifierKind.Phone:
          if (!AuthInputRules.TryNormalizePhone(Identifier, false, out var phone))
          {
            SetFieldError("Identifier", "auth.error.phone.invalid");
            return;
          }

          await RequestOtpCoreAsync(phone, "login", operation, "Identifier").ConfigureAwait(true);
          return;
      }
    }
    catch (HttpRequestException)
    {
      if (IsOperationStageCurrent(operation))
      {
        Error = Translate("auth.error.network.unavailable");
      }
    }
    catch (OperationCanceledException) when (operation.Token.IsCancellationRequested) { }
    catch (OperationCanceledException)
    {
      if (IsOperationStageCurrent(operation))
      {
        Error = Translate("auth.error.network.timeout");
      }
    }
    finally
    {
      EndOperation(operation);
    }
  }

  public async Task SubmitPasswordAsync(CancellationToken cancellationToken = default)
  {
    if (Stage != AuthStageIdentifier.EmailPassword || !TryBeginOperation(cancellationToken, out var operation))
    {
      return;
    }

    ClearAllErrors();
    try
    {
      if (!AuthInputRules.IsEmail(Email))
      {
        SetFieldError("Email", "auth.error.email.invalid");
        return;
      }

      if (string.IsNullOrWhiteSpace(Password))
      {
        SetFieldError("Password", "auth.error.password.required");
        return;
      }

      var result = await _api.LoginEmailAsync(new LoginEmailCommand(Email, Password), operation.Token).ConfigureAwait(true);
      if (!IsCurrent(operation))
      {
        ClearSecretIfCurrentCancellation(operation, () => Password = string.Empty);
        return;
      }

      await AcceptResultAsync(result, operation, "Password", clearSecretOnSuccess: () =>
      {
        Password = string.Empty;
        OtpCode = string.Empty;
      }).ConfigureAwait(true);
    }
    catch (HttpRequestException)
    {
      if (IsCurrent(operation))
      {
        Error = Translate("auth.error.network.unavailable");
      }
    }
    catch (OperationCanceledException) when (operation.Token.IsCancellationRequested)
    {
      ClearSecretIfCurrentCancellation(operation, () => Password = string.Empty);
    }
    catch (OperationCanceledException)
    {
      if (IsCurrent(operation))
      {
        Error = Translate("auth.error.network.timeout");
      }
    }
    finally
    {
      EndOperation(operation);
    }
  }

  public async Task RegisterEmailAsync(CancellationToken cancellationToken = default)
  {
    if (Stage != AuthStageIdentifier.SignupEmail || !TryBeginOperation(cancellationToken, out var operation))
    {
      return;
    }

    ClearAllErrors();
    try
    {
      if (!AuthInputRules.IsEmail(Email))
      {
        SetFieldError("Email", "auth.error.email.invalid");
        return;
      }

      if (!AuthInputRules.IsNewPassword(Password))
      {
        SetFieldError("Password", "auth.error.password.policy");
        return;
      }

      var result = await _api.RegisterEmailAsync(new RegisterEmailCommand(Email, Password), operation.Token).ConfigureAwait(true);
      if (!IsCurrent(operation))
      {
        ClearSecretIfCurrentCancellation(operation, () => Password = string.Empty);
        return;
      }

      await AcceptResultAsync(result, operation, "Email", clearSecretOnSuccess: () =>
      {
        Password = string.Empty;
        OtpCode = string.Empty;
      }).ConfigureAwait(true);
    }
    catch (HttpRequestException)
    {
      if (IsCurrent(operation))
      {
        Error = Translate("auth.error.network.unavailable");
      }
    }
    catch (OperationCanceledException) when (operation.Token.IsCancellationRequested)
    {
      ClearSecretIfCurrentCancellation(operation, () => Password = string.Empty);
    }
    catch (OperationCanceledException)
    {
      if (IsCurrent(operation))
      {
        Error = Translate("auth.error.network.timeout");
      }
    }
    finally
    {
      EndOperation(operation);
    }
  }

  public async Task RequestSignupOtpAsync(CancellationToken cancellationToken = default)
  {
    if (Stage != AuthStageIdentifier.SignupPhone || !TryBeginOperation(cancellationToken, out var operation))
    {
      return;
    }

    ClearAllErrors();
    try
    {
      if (!AuthInputRules.TryNormalizePhone(PhoneNumber, true, out var normalized))
      {
        SetFieldError("PhoneNumber", "auth.error.phone.invalid");
        return;
      }

      await RequestOtpCoreAsync(normalized, "signup", operation, "PhoneNumber").ConfigureAwait(true);
    }
    catch (HttpRequestException)
    {
      if (IsCurrent(operation))
      {
        Error = Translate("auth.error.network.unavailable");
      }
    }
    catch (OperationCanceledException) when (operation.Token.IsCancellationRequested) { }
    catch (OperationCanceledException)
    {
      if (IsCurrent(operation))
      {
        Error = Translate("auth.error.network.timeout");
      }
    }
    finally
    {
      EndOperation(operation);
    }
  }

  public async Task VerifyOtpAsync(CancellationToken cancellationToken = default)
  {
    if (Stage != AuthStageIdentifier.Otp || Challenge is not { } challenge || !TryBeginOperation(cancellationToken, out var operation))
    {
      return;
    }

    ClearAllErrors();
    try
    {
      if (!OtpCodeRegex.IsMatch(OtpCode))
      {
        SetFieldError("OtpCode", "auth.error.otp.invalid");
        return;
      }

      var result = await _api.VerifyOtpAsync(new VerifyOtpCommand(challenge.ChallengeId, OtpCode), operation.Token).ConfigureAwait(true);
      if (!IsCurrent(operation))
      {
        ClearSecretIfCurrentCancellation(operation, () => OtpCode = string.Empty);
        return;
      }

      var accepted = await AcceptResultAsync(result, operation, "OtpCode", clearSecretOnSuccess: () =>
      {
        OtpCode = string.Empty;
        Challenge = null;
      }).ConfigureAwait(true);

      if (accepted)
      {
        Password = string.Empty;
      }
    }
    catch (HttpRequestException)
    {
      if (IsCurrent(operation))
      {
        Error = Translate("auth.error.network.unavailable");
      }
    }
    catch (OperationCanceledException) when (operation.Token.IsCancellationRequested)
    {
      ClearSecretIfCurrentCancellation(operation, () => OtpCode = string.Empty);
    }
    catch (OperationCanceledException)
    {
      if (IsCurrent(operation))
      {
        Error = Translate("auth.error.network.timeout");
      }
    }
    finally
    {
      EndOperation(operation);
    }
  }

  public async Task ResendOtpAsync(CancellationToken cancellationToken = default)
  {
    if (Stage != AuthStageIdentifier.Otp || Challenge is not { } challenge)
    {
      return;
    }

    RefreshCountdown();
    if (!CanResendOtp)
    {
      Error = Translate("auth.error.otp.cooldown");
      return;
    }

    if (!TryBeginOperation(cancellationToken, out var operation))
    {
      return;
    }

    ClearAllErrors();
    try
    {
      await RequestOtpCoreAsync(challenge.PhoneNumber, challenge.Purpose, operation,
        challenge.Purpose == "signup" ? "PhoneNumber" : "Identifier").ConfigureAwait(true);
      if (!IsCurrent(operation))
      {
        ClearSecretIfCurrentCancellation(operation, () => OtpCode = string.Empty);
        return;
      }

      OtpCode = string.Empty;
    }
    catch (HttpRequestException)
    {
      if (IsCurrent(operation))
      {
        Error = Translate("auth.error.network.unavailable");
      }
    }
    catch (OperationCanceledException) when (operation.Token.IsCancellationRequested)
    {
      ClearSecretIfCurrentCancellation(operation, () => OtpCode = string.Empty);
    }
    catch (OperationCanceledException)
    {
      if (IsCurrent(operation))
      {
        Error = Translate("auth.error.network.timeout");
      }
    }
    finally
    {
      EndOperation(operation);
    }
  }

  public Task ChangeIdentifierAsync()
  {
    CancelInFlight();
    ClearAllErrors();
    SetStage(AuthStageIdentifier.Identifier, clearChallenge: true, clearOtp: true, clearPassword: true);
    return Task.CompletedTask;
  }

  public Task BackAsync()
  {
    CancelInFlight();
    ClearAllErrors();
    switch (Stage)
    {
      case AuthStageIdentifier.Otp:
        if (Challenge?.Purpose == "signup")
        {
          SetStage(AuthStageIdentifier.SignupPhone, clearChallenge: true, clearOtp: true, clearPassword: true);
        }
        else
        {
          Identifier = Challenge?.PhoneNumber ?? Identifier;
          SetStage(AuthStageIdentifier.Identifier, clearChallenge: true, clearOtp: true, clearPassword: true);
        }
        break;

      case AuthStageIdentifier.EmailPassword:
      case AuthStageIdentifier.SignupEmail:
      case AuthStageIdentifier.SignupPhone:
        SetStage(AuthStageIdentifier.Identifier, clearChallenge: true, clearOtp: true, clearPassword: true);
        break;
    }
    return Task.CompletedTask;
  }

  public Task ChooseSignupMethodAsync(AuthStageIdentifier stage)
  {
    if (stage is not (AuthStageIdentifier.SignupEmail or AuthStageIdentifier.SignupPhone))
    {
      return Task.CompletedTask;
    }

    CancelInFlight();
    ClearAllErrors();
    SetStage(stage, clearChallenge: true, clearOtp: true, clearPassword: true);
    return Task.CompletedTask;
  }

  public void RefreshCountdown()
  {
    if (Challenge is not { } challenge)
    {
      ResendSeconds = 0;
      ExpirySeconds = 0;
      CanResend = false;
      NotifyStateChanged();
      return;
    }

    var elapsed = _timeProvider.GetElapsedTime(_challengeTimestamp);
    var serverNow = challenge.ServerNow + elapsed;
    var resend = challenge.ResendAllowedAt - serverNow;
    var expiry = challenge.ExpiresAt - serverNow;

    ResendSeconds = (int)Math.Max(0, Math.Ceiling(resend.TotalSeconds));
    ExpirySeconds = IsChallengeTerminal ? 0 : (int)Math.Max(0, Math.Ceiling(expiry.TotalSeconds));
    CanResend = ResendSeconds == 0 && IsNotBusy;
    NotifyStateChanged();
  }

  private async Task RequestOtpCoreAsync(string phoneNumber, string purpose, OperationContext operation, string field)
  {
    var result = await _api.RequestOtpAsync(new RequestOtpCommand(phoneNumber, purpose), operation.Token).ConfigureAwait(true);
    if (!IsCurrent(operation))
    {
      return;
    }

    if (result.Success && result.Data is { } data)
    {
      PhoneNumber = phoneNumber;
      if (purpose == "login")
      {
        Identifier = phoneNumber;
      }

      Challenge = AuthChallenge.FromResponse(data, phoneNumber, purpose);
      SetStage(AuthStageIdentifier.Otp, clearChallenge: false, clearOtp: true, clearPassword: true);
      return;
    }

    ApplyIdentityError(result.Code, field);
    if (Error is null && !_fieldErrors.ContainsKey(field))
    {
      Error = Translate(result.HttpStatus is >= 500 ? "auth.error.network.unavailable" : "auth.error.form.generic");
    }
  }

  private async Task<bool> AcceptResultAsync<TSession>(
    ApiResult<TSession> result,
    OperationContext operation,
    string primaryField,
    Action clearSecretOnSuccess) where TSession : AuthSessionResponse
  {
    if (!result.Success || result.Data is null)
    {
      ApplyIdentityError(result.Code, primaryField);
      if (Error is null && !_fieldErrors.ContainsKey(primaryField))
      {
        Error = Translate(result.HttpStatus is >= 500 ? "auth.error.network.unavailable" : "auth.error.form.generic");
      }
      return false;
    }

    if (string.IsNullOrWhiteSpace(result.Data.AccessToken))
    {
      Error = Translate("auth.error.session.token_missing");
      return false;
    }

    try
    {
      if (!await _sessionManager.AcceptAsync(result.Data, operation.Token).ConfigureAwait(true))
      {
        return false;
      }
    }
    catch (AuthStoreException)
    {
      if (IsCurrent(operation))
      {
        Error = Translate("auth.error.storage.failed");
      }
      return false;
    }

    if (!IsOperationStageCurrent(operation))
    {
      return false;
    }

    clearSecretOnSuccess();
    OtpCode = string.Empty;
    if (!IsOperationStageCurrent(operation))
    {
      return false;
    }

    AcceptedSession?.Invoke(this, new AcceptedSessionEventArgs(result.Data));
    return true;
  }

  private void ApplyIdentityError(int code, string field)
  {
    switch (code)
    {
      case (int)IdentityErrorCode.UserNotFound:
        SetFieldError(field, "auth.error.identifier.not_found");
        break;
      case (int)IdentityErrorCode.PhoneInvalid:
        SetFieldError(field, "auth.error.phone.invalid");
        break;
      case (int)IdentityErrorCode.OtpInvalid:
        SetFieldError("OtpCode", "auth.error.otp.invalid");
        break;
      case (int)IdentityErrorCode.InvalidCredentials:
        SetFieldError(field, "auth.error.credentials.invalid");
        break;
      case (int)IdentityErrorCode.DuplicateIdentity:
        SetFieldError(field, "auth.error.identity.duplicate");
        break;
      case (int)IdentityErrorCode.ChallengeExpired:
        MarkChallengeTerminal(ChallengeTerminalState.Expired);
        Error = Translate("auth.error.challenge.expired");
        break;
      case (int)IdentityErrorCode.ChallengeUsed:
        MarkChallengeTerminal(ChallengeTerminalState.Used);
        Error = Translate("auth.error.challenge.used");
        break;
      case (int)IdentityErrorCode.ChallengeLocked:
        MarkChallengeTerminal(ChallengeTerminalState.Locked);
        Error = Translate("auth.error.challenge.locked");
        break;
      case (int)IdentityErrorCode.OtpCooldown:
        Error = Translate("auth.error.otp.cooldown");
        break;
      case (int)IdentityErrorCode.DeliveryUnavailable:
        Error = Translate("auth.error.delivery.unavailable");
        break;
    }
  }

  private string Translate(string key) => _translate(key);

  private void SetStage(AuthStageIdentifier stage, bool clearChallenge, bool clearOtp, bool clearPassword)
  {
    Interlocked.Increment(ref _stageVersion);
    Stage = stage;
    if (clearChallenge)
    {
      Challenge = null;
    }
    if (clearOtp)
    {
      OtpCode = string.Empty;
    }
    if (clearPassword)
    {
      Password = string.Empty;
    }

    NotifyStateChanged();
  }

  private void ClearAllErrors()
  {
    if (_fieldErrors.Count > 0)
    {
      _fieldErrors.Clear();
      NotifyFieldErrorChanged();
    }
    Error = null;
  }

  private void SetFieldError(string field, string key)
  {
    _fieldErrors[field] = Translate(key);
    NotifyFieldErrorChanged();
  }

  private void CancelInFlight()
  {
    CancellationTokenSource? source;
    lock (_operationGate)
    {
      source = _inflight;
      _inflight = null;
      IsBusy = false;
    }
    source?.Cancel();
    NotifyStateChanged();
  }

  private bool TryBeginOperation(CancellationToken cancellationToken, out OperationContext operation)
  {
    lock (_operationGate)
    {
      if (IsBusy)
      {
        operation = default;
        return false;
      }

      var source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
      _inflight = source;
      IsBusy = true;
      operation = new OperationContext(Volatile.Read(ref _stageVersion), source);
      NotifyStateChanged();
      return true;
    }
  }

  private bool IsCurrent(OperationContext operation) =>
    !operation.Token.IsCancellationRequested &&
    operation.Version == Volatile.Read(ref _stageVersion);

  private bool IsOperationStageCurrent(OperationContext operation) =>
    operation.Version == Volatile.Read(ref _stageVersion);

  private void EndOperation(OperationContext operation)
  {
    lock (_operationGate)
    {
      if (ReferenceEquals(_inflight, operation.Source))
      {
        _inflight = null;
        IsBusy = false;
      }
    }

    operation.Source.Dispose();
    RefreshCountdown();
    NotifyStateChanged();
  }

  private void NotifyStateChanged()
  {
    OnPropertyChanged(nameof(CanContinue));
    OnPropertyChanged(nameof(IsIdentifierStage));
    OnPropertyChanged(nameof(IsEmailPasswordStage));
    OnPropertyChanged(nameof(IsSignupEmailStage));
    OnPropertyChanged(nameof(IsSignupPhoneStage));
    OnPropertyChanged(nameof(IsOtpStage));
    OnPropertyChanged(nameof(CanSubmitPassword));
    OnPropertyChanged(nameof(CanRegisterEmail));
    OnPropertyChanged(nameof(CanRequestSignupOtp));
    OnPropertyChanged(nameof(CanVerifyOtp));
    OnPropertyChanged(nameof(CanResendOtp));
    OnPropertyChanged(nameof(CanChangeIdentifier));
    OnPropertyChanged(nameof(CanBack));
    OnPropertyChanged(nameof(CanChooseSignupMethod));
    ContinueCommand.NotifyCanExecuteChanged();
    SubmitPasswordCommand.NotifyCanExecuteChanged();
    RegisterEmailCommand.NotifyCanExecuteChanged();
    RequestSignupOtpCommand.NotifyCanExecuteChanged();
    VerifyOtpCommand.NotifyCanExecuteChanged();
    ResendOtpCommand.NotifyCanExecuteChanged();
    ChangeIdentifierCommand.NotifyCanExecuteChanged();
    BackCommand.NotifyCanExecuteChanged();
    ChooseSignupMethodCommand.NotifyCanExecuteChanged();
  }

  private void NotifyFieldErrorChanged()
  {
    OnPropertyChanged(nameof(FieldErrors));
    OnPropertyChanged(nameof(IdentifierError));
    OnPropertyChanged(nameof(EmailError));
    OnPropertyChanged(nameof(PhoneNumberError));
    OnPropertyChanged(nameof(PasswordError));
    OnPropertyChanged(nameof(OtpError));
  }

  private string? TryReadFieldError(string field) =>
    _fieldErrors.TryGetValue(field, out var value) ? value : null;

  private void ClearSecretIfCurrentCancellation(OperationContext operation, Action clearSecret)
  {
    if (operation.Token.IsCancellationRequested && IsOperationStageCurrent(operation))
    {
      clearSecret();
    }
  }

  private void MarkChallengeTerminal(ChallengeTerminalState state)
  {
    if (_challengeTerminalState == state)
    {
      return;
    }

    _challengeTerminalState = state;
    RefreshCountdown();
  }

  public void Dispose()
  {
    CancelInFlight();
  }

  private readonly record struct OperationContext(int Version, CancellationTokenSource Source)
  {
    public CancellationToken Token => Source.Token;
  }

  private enum ChallengeTerminalState
  {
    None,
    Expired,
    Used,
    Locked
  }
}
