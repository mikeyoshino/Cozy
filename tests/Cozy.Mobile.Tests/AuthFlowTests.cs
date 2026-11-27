namespace Cozy.Mobile.Tests;

using Cozy.Contracts.Features.Identity;
using Cozy.Contracts.Features.Identity.Authentication;
using Cozy.Contracts.Features.Identity.VerifyOtp;
using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Core.Auth;
using Cozy.Mobile.Tests.Fakes;
using Xunit;

public sealed class AuthFlowTests
{
  private static CancellationToken Ct => TestContext.Current.CancellationToken;

  [Fact]
  public async Task Continue_with_invalid_identifier_sets_field_error_without_calling_api()
  {
    var api = new FakeCozyApi();
    var vm = CreateViewModel(api);

    vm.Identifier = "nope";
    await vm.ContinueAsync(Ct);

    Assert.Equal(AuthStageIdentifier.Identifier, vm.Stage);
    Assert.Equal("auth.error.identifier.invalid", vm.FieldErrors["Identifier"]);
  }

  [Fact]
  public async Task Continue_with_email_moves_to_password_stage_without_server_existence_query()
  {
    var api = new FakeCozyApi();
    var requestCalls = 0;
    api.RequestOtpHandler = (_, _) =>
    {
      requestCalls++;
      return Task.FromResult(FakeCozyApiAuthExtensions.Fail<RequestOtpResponse>(503, 1009));
    };
    var vm = CreateViewModel(api);

    vm.Identifier = "member@example.com";
    await vm.ContinueAsync(Ct);

    Assert.Equal(AuthStageIdentifier.EmailPassword, vm.Stage);
    Assert.Equal("member@example.com", vm.Email);
    Assert.Equal(0, requestCalls);
  }

  [Fact]
  public async Task Continue_with_phone_requests_login_otp_and_enters_otp_stage()
  {
    var api = new FakeCozyApi();
    RequestOtpCommand? captured = null;
    api.RequestOtpHandler = (command, _) =>
    {
      captured = command;
      return Task.FromResult(ApiResult<RequestOtpResponse>.Ok(
        new(Guid.NewGuid(), DateTimeOffset.Parse("2026-11-26T12:00:00Z"), DateTimeOffset.Parse("2026-11-26T12:05:00Z"),
          DateTimeOffset.Parse("2026-11-26T12:01:00Z"), "654321")));
    };
    var vm = CreateViewModel(api);

    vm.Identifier = "0812345678";
    await vm.ContinueAsync(Ct);

    Assert.Equal(AuthStageIdentifier.Otp, vm.Stage);
    Assert.NotNull(captured);
    Assert.Equal("login", captured!.Purpose);
    Assert.Equal("0812345678", captured.PhoneNumber);
    Assert.Equal("654321", vm.Challenge!.DevelopmentCode);
  }

  [Fact]
  public async Task Continue_phone_network_failure_keeps_identifier_and_sets_retryable_error()
  {
    var api = new FakeCozyApi
    {
      RequestOtpHandler = (_, _) => throw new HttpRequestException("offline")
    };
    var vm = CreateViewModel(api);
    vm.Identifier = "+66812345678";

    await vm.ContinueAsync(Ct);

    Assert.Equal(AuthStageIdentifier.Identifier, vm.Stage);
    Assert.Equal("+66812345678", vm.Identifier);
    Assert.Equal("auth.error.network.unavailable", vm.Error);
  }

  [Fact]
  public async Task Continue_phone_timeout_keeps_identifier_and_sets_timeout_error()
  {
    var api = new FakeCozyApi
    {
      RequestOtpHandler = (_, _) => throw new OperationCanceledException("timeout")
    };
    var vm = CreateViewModel(api);
    vm.Identifier = "+66812345678";

    await vm.ContinueAsync(Ct);

    Assert.Equal(AuthStageIdentifier.Identifier, vm.Stage);
    Assert.Equal("+66812345678", vm.Identifier);
    Assert.Equal("auth.error.network.timeout", vm.Error);
  }

  [Fact]
  public async Task Choose_signup_method_is_available_from_identifier_and_signup_tabs()
  {
    var vm = CreateViewModel(new FakeCozyApi());

    Assert.True(vm.ChooseSignupMethodCommand.CanExecute(AuthStageIdentifier.SignupEmail));
    Assert.True(vm.ChooseSignupMethodCommand.CanExecute(AuthStageIdentifier.SignupPhone));

    await vm.ChooseSignupMethodAsync(AuthStageIdentifier.SignupEmail);
    Assert.Equal(AuthStageIdentifier.SignupEmail, vm.Stage);
    Assert.True(vm.ChooseSignupMethodCommand.CanExecute(AuthStageIdentifier.SignupPhone));

    await vm.ChooseSignupMethodAsync(AuthStageIdentifier.SignupPhone);
    Assert.Equal(AuthStageIdentifier.SignupPhone, vm.Stage);
    Assert.True(vm.ChooseSignupMethodCommand.CanExecute(AuthStageIdentifier.SignupEmail));
  }

  [Fact]
  public async Task Signup_phone_requires_plus_country_code()
  {
    var api = new FakeCozyApi();
    var vm = CreateViewModel(api);
    await vm.ChooseSignupMethodAsync(AuthStageIdentifier.SignupPhone);
    vm.PhoneNumber = "0812345678";

    await vm.RequestSignupOtpAsync(Ct);

    Assert.Equal("auth.error.phone.invalid", vm.FieldErrors["PhoneNumber"]);
    Assert.Null(vm.Challenge);
  }

  [Fact]
  public async Task Register_email_enforces_unicode_password_policy_without_trimming_or_transforming()
  {
    var api = new FakeCozyApi();
    RegisterEmailCommand? captured = null;
    api.RegisterEmailHandler = (command, _) =>
    {
      captured = command;
      return Task.FromResult(ApiResult<AuthSessionResponse>.Ok(
        FakeCozyApiAuthExtensions.Session("token-unicode", email: command.Email)));
    };
    var vm = CreateViewModel(api);
    await vm.ChooseSignupMethodAsync(AuthStageIdentifier.SignupEmail);
    vm.Email = "member@example.com";
    vm.Password = "😀😀😀😀😀😀";

    await vm.RegisterEmailAsync(Ct);
    Assert.Equal("auth.error.password.policy", vm.FieldErrors["Password"]);

    vm.Password = "  😀😀😀😀😀😀😀😀😀😀😀😀  ";
    await vm.RegisterEmailAsync(Ct);

    Assert.NotNull(captured);
    Assert.Equal("  😀😀😀😀😀😀😀😀😀😀😀😀  ", captured!.Password);
  }

  [Fact]
  public async Task Verify_otp_validates_exactly_six_ascii_digits()
  {
    var api = new FakeCozyApi();
    api.RequestOtpResult = ApiResult<RequestOtpResponse>.Ok(
      new(Guid.NewGuid(), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMinutes(3), DateTimeOffset.UtcNow, null));
    var vm = CreateViewModel(api);
    vm.Identifier = "+66812345678";
    await vm.ContinueAsync(Ct);
    vm.OtpCode = "１２３４５６";

    await vm.VerifyOtpAsync(Ct);

    Assert.Equal("auth.error.otp.invalid", vm.FieldErrors["OtpCode"]);
  }

  [Fact]
  public async Task Resend_obeys_cooldown_and_updates_countdown_from_server_clock()
  {
    var now = new DateTimeOffset(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);
    var clock = new ManualTimeProvider(now);
    var api = new FakeCozyApi
    {
      RequestOtpResult = ApiResult<RequestOtpResponse>.Ok(
        new(Guid.NewGuid(), now, now.AddMinutes(5), now.AddSeconds(30), "111111"))
    };
    var vm = CreateViewModel(api, clock);
    vm.Identifier = "+66812345678";
    await vm.ContinueAsync(Ct);

    vm.RefreshCountdown();
    Assert.False(vm.CanResend);
    Assert.Equal(30, vm.ResendSeconds);
    Assert.Equal(300, vm.ExpirySeconds);

    clock.Advance(TimeSpan.FromSeconds(31));
    vm.RefreshCountdown();
    Assert.True(vm.CanResend);
  }

  [Fact]
  public async Task Resend_requests_same_purpose_and_replaces_challenge_and_code()
  {
    var api = new FakeCozyApi();
    var firstId = Guid.NewGuid();
    var secondId = Guid.NewGuid();
    var calls = 0;
    api.RequestOtpHandler = (command, _) =>
    {
      calls++;
      var id = calls == 1 ? firstId : secondId;
      var code = calls == 1 ? "123456" : "654321";
      var now = DateTimeOffset.UtcNow;
      return Task.FromResult(ApiResult<RequestOtpResponse>.Ok(
        new(id, now, now.AddMinutes(4), now, code)));
    };

    var vm = CreateViewModel(api);
    vm.Identifier = "+66812345678";
    await vm.ContinueAsync(Ct);
    vm.OtpCode = "111111";

    await vm.ResendOtpAsync(Ct);

    Assert.Equal(2, calls);
    Assert.Equal(secondId, vm.Challenge!.ChallengeId);
    Assert.Equal(string.Empty, vm.OtpCode);
  }

  [Fact]
  public async Task Login_phone_unknown_failure_uses_generic_form_error_and_login_purpose()
  {
    var api = new FakeCozyApi();
    string? purpose = null;
    api.RequestOtpHandler = (command, _) =>
    {
      purpose = command.Purpose;
      return Task.FromResult(ApiResult<RequestOtpResponse>.Fail(499, "weird"));
    };
    var vm = CreateViewModel(api);
    vm.Identifier = "+66812345678";

    await vm.ContinueAsync(Ct);

    Assert.Equal("login", purpose);
    Assert.Equal("auth.error.form.generic", vm.Error);
  }

  [Theory]
  [InlineData((int)IdentityErrorCode.ChallengeExpired, "auth.error.challenge.expired")]
  [InlineData((int)IdentityErrorCode.ChallengeUsed, "auth.error.challenge.used")]
  [InlineData((int)IdentityErrorCode.ChallengeLocked, "auth.error.challenge.locked")]
  public async Task Verify_otp_handles_terminal_challenge_states_without_countdown_reactivation(int code, string errorKey)
  {
    var now = new DateTimeOffset(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);
    var clock = new ManualTimeProvider(now);
    var api = new FakeCozyApi
    {
      RequestOtpResult = ApiResult<RequestOtpResponse>.Ok(
        new(Guid.NewGuid(), now, now.AddMinutes(5), now, null)),
      VerifyOtpResult = ApiResult<VerifyOtpResponse>.Fail(code, "invalid", httpStatus: 422)
    };
    var vm = CreateViewModel(api, clock);
    vm.Identifier = "+66812345678";
    await vm.ContinueAsync(Ct);
    vm.OtpCode = "123456";

    await vm.VerifyOtpAsync(Ct);
    clock.Advance(TimeSpan.FromSeconds(30));
    vm.RefreshCountdown();

    Assert.Equal(errorKey, vm.Error);
    Assert.Equal(0, vm.ExpirySeconds);
    Assert.False(vm.CanVerifyOtp);
  }

  [Fact]
  public async Task Submit_password_success_raises_accepted_session_only_after_local_secret_clear()
  {
    var api = new FakeCozyApi
    {
      LoginEmailResult = ApiResult<AuthSessionResponse>.Ok(FakeCozyApiAuthExtensions.Session("token-accepted", email: "member@example.com"))
    };
    var store = new InMemoryAuthStore();
    var manager = new AuthSessionManager(api, store);
    var vm = CreateViewModel(api, manager: manager);
    var accepted = 0;
    var passwordAtEvent = "not-set";
    var otpAtEvent = "not-set";
    vm.AcceptedSession += (_, _) =>
    {
      accepted++;
      passwordAtEvent = vm.Password;
      otpAtEvent = vm.OtpCode;
    };
    vm.Identifier = "member@example.com";
    await vm.ContinueAsync(Ct);
    vm.Password = "long-password😀😀";
    vm.OtpCode = "123456";

    await vm.SubmitPasswordAsync(Ct);

    Assert.Equal(1, accepted);
    Assert.Equal("token-accepted", await store.GetTokenAsync());
    Assert.Equal(string.Empty, vm.Password);
    Assert.Equal(string.Empty, vm.OtpCode);
    Assert.Equal(string.Empty, passwordAtEvent);
    Assert.Equal(string.Empty, otpAtEvent);
  }

  [Fact]
  public async Task Flow_does_not_forward_manager_accepted_session_events()
  {
    var api = new FakeCozyApi();
    var store = new InMemoryAuthStore();
    var manager = new AuthSessionManager(api, store);
    var vm = CreateViewModel(api, manager: manager);
    var accepted = 0;
    vm.AcceptedSession += (_, _) => accepted++;

    await manager.AcceptAsync(FakeCozyApiAuthExtensions.Session("external"), Ct);

    Assert.Equal(0, accepted);
  }

  [Fact]
  public async Task Storage_failure_surfaces_error_and_never_raises_accepted_session()
  {
    var api = new FakeCozyApi
    {
      LoginEmailResult = ApiResult<AuthSessionResponse>.Ok(FakeCozyApiAuthExtensions.Session("token-storage", email: "member@example.com"))
    };
    var store = new ThrowingStore();
    var manager = new AuthSessionManager(api, store);
    var vm = CreateViewModel(api, manager: manager);
    var accepted = 0;
    vm.AcceptedSession += (_, _) => accepted++;
    vm.Identifier = "member@example.com";
    await vm.ContinueAsync(Ct);
    vm.Password = "long-password😀😀";

    await vm.SubmitPasswordAsync(Ct);

    Assert.Equal(0, accepted);
    Assert.Equal("auth.error.storage.failed", vm.Error);
  }

  [Fact]
  public async Task Duplicate_submit_is_guarded_and_only_one_request_is_sent()
  {
    var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var calls = 0;
    var api = new FakeCozyApi
    {
      LoginEmailHandler = async (_, _) =>
      {
        Interlocked.Increment(ref calls);
        await gate.Task;
        return ApiResult<AuthSessionResponse>.Ok(FakeCozyApiAuthExtensions.Session("token", email: "member@example.com"));
      }
    };
    var vm = CreateViewModel(api);
    vm.Identifier = "member@example.com";
    await vm.ContinueAsync(Ct);
    vm.Password = "long-password😀😀";

    var first = vm.SubmitPasswordAsync(Ct);
    var second = vm.SubmitPasswordAsync(Ct);
    gate.TrySetResult();
    await Task.WhenAll(first, second);

    Assert.Equal(1, calls);
  }

  [Fact]
  public async Task Stage_change_cancels_inflight_and_stale_success_cannot_store_session()
  {
    var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var api = new FakeCozyApi
    {
      LoginEmailHandler = async (_, _) =>
      {
        await gate.Task;
        return ApiResult<AuthSessionResponse>.Ok(FakeCozyApiAuthExtensions.Session("token-late", email: "member@example.com"));
      }
    };
    var store = new InMemoryAuthStore();
    var manager = new AuthSessionManager(api, store);
    var vm = CreateViewModel(api, manager: manager);
    vm.Identifier = "member@example.com";
    await vm.ContinueAsync(Ct);
    vm.Password = "long-password😀😀";
    var pending = vm.SubmitPasswordAsync(Ct);

    await vm.ChangeIdentifierAsync();
    gate.TrySetResult();
    await pending;

    Assert.Equal(AuthStageIdentifier.Identifier, vm.Stage);
    Assert.Null(await store.GetTokenAsync());
  }

  [Fact]
  public async Task Back_and_signup_tab_commands_can_execute_while_busy_to_cancel_inflight()
  {
    var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var api = new FakeCozyApi
    {
      LoginEmailHandler = async (_, ct) =>
      {
        await gate.Task;
        ct.ThrowIfCancellationRequested();
        return ApiResult<AuthSessionResponse>.Ok(FakeCozyApiAuthExtensions.Session("token-late", email: "member@example.com"));
      }
    };
    var vm = CreateViewModel(api);
    vm.Identifier = "member@example.com";
    await vm.ContinueAsync(Ct);
    vm.Password = "old-password😀😀";

    var pending = vm.SubmitPasswordAsync(Ct);
    Assert.True(vm.BackCommand.CanExecute(null));
    Assert.True(vm.ChooseSignupMethodCommand.CanExecute(AuthStageIdentifier.SignupPhone));

    await vm.BackAsync();
    vm.Identifier = "member@example.com";
    await vm.ContinueAsync(Ct);
    vm.Password = "new-password😀😀";
    gate.TrySetResult();
    await pending;

    Assert.Equal(AuthStageIdentifier.EmailPassword, vm.Stage);
    Assert.Equal("new-password😀😀", vm.Password);
  }

  [Fact]
  public async Task Cancellation_of_current_operation_clears_password_even_when_api_ignores_token()
  {
    var api = new FakeCozyApi
    {
      LoginEmailHandler = async (_, _) =>
      {
        await Task.Delay(10, Ct);
        return ApiResult<AuthSessionResponse>.Ok(FakeCozyApiAuthExtensions.Session("ignored-cancel", email: "member@example.com"));
      }
    };
    var vm = CreateViewModel(api);
    vm.Identifier = "member@example.com";
    await vm.ContinueAsync(Ct);
    vm.Password = "cancel-me😀😀";
    using var source = new CancellationTokenSource();

    var pending = vm.SubmitPasswordAsync(source.Token);
    source.Cancel();
    await pending;

    Assert.Equal(string.Empty, vm.Password);
  }

  [Fact]
  public async Task Typed_field_error_properties_follow_dictionary_values()
  {
    var now = DateTimeOffset.UtcNow;
    var api = new FakeCozyApi
    {
      RequestOtpResult = ApiResult<RequestOtpResponse>.Ok(
        new(Guid.NewGuid(), now, now.AddMinutes(5), now, null))
    };
    var vm = CreateViewModel(api);

    vm.Identifier = "invalid";
    await vm.ContinueAsync(Ct);
    Assert.Equal(vm.FieldErrors["Identifier"], vm.IdentifierError);

    vm.Identifier = "member@example.com";
    await vm.ContinueAsync(Ct);
    Assert.Null(vm.IdentifierError);

    vm.Password = "";
    await vm.SubmitPasswordAsync(Ct);
    Assert.Equal(vm.FieldErrors["Password"], vm.PasswordError);

    await vm.ChooseSignupMethodAsync(AuthStageIdentifier.SignupEmail);
    vm.Email = "bad-email";
    vm.Password = "long-password😀😀";
    await vm.RegisterEmailAsync(Ct);
    Assert.Equal(vm.FieldErrors["Email"], vm.EmailError);

    await vm.ChooseSignupMethodAsync(AuthStageIdentifier.SignupPhone);
    vm.PhoneNumber = "0812345678";
    await vm.RequestSignupOtpAsync(Ct);
    Assert.Equal(vm.FieldErrors["PhoneNumber"], vm.PhoneNumberError);

    await vm.ChangeIdentifierAsync();
    vm.Identifier = "+66812345678";
    await vm.ContinueAsync(Ct);
    vm.OtpCode = "１２３４５６";
    await vm.VerifyOtpAsync(Ct);
    Assert.Equal(vm.FieldErrors["OtpCode"], vm.OtpError);
  }

  [Fact]
  public async Task Typed_field_error_properties_raise_property_changed_on_set_and_clear()
  {
    var vm = CreateViewModel(new FakeCozyApi());
    var changes = new List<string>();
    vm.PropertyChanged += (_, eventArgs) => changes.Add(eventArgs.PropertyName ?? string.Empty);

    vm.Identifier = "invalid";
    await vm.ContinueAsync(Ct);
    vm.Identifier = "member@example.com";
    await vm.ContinueAsync(Ct);

    Assert.Contains(nameof(AuthFlowViewModel.IdentifierError), changes);
  }

  [Fact]
  public async Task Transient_server_failure_keeps_credentials_for_retry()
  {
    var api = new FakeCozyApi
    {
      LoginEmailResult = FakeCozyApiAuthExtensions.Fail<AuthSessionResponse>(503, 1009, "temp")
    };
    var vm = CreateViewModel(api);
    vm.Identifier = "member@example.com";
    await vm.ContinueAsync(Ct);
    vm.Password = "long-password😀😀";

    await vm.SubmitPasswordAsync(Ct);

    Assert.Equal("long-password😀😀", vm.Password);
    Assert.Equal(AuthStageIdentifier.EmailPassword, vm.Stage);
  }

  private static AuthFlowViewModel CreateViewModel(
    FakeCozyApi api,
    TimeProvider? clock = null,
    AuthSessionManager? manager = null)
  {
    manager ??= new AuthSessionManager(api, new InMemoryAuthStore());
    return new AuthFlowViewModel(api, manager, key => key, clock ?? TimeProvider.System);
  }

  private sealed class ThrowingStore : IAuthStore
  {
    public event EventHandler? Changed
    {
      add { }
      remove { }
    }
    public Task<string?> GetTokenAsync() => Task.FromResult<string?>(null);
    public Task SetTokenAsync(string token) => throw new AuthStoreException("storage failure");
    public Task ClearAsync() => Task.CompletedTask;
    public Task<bool> ClearIfCurrentAsync(string expectedToken) => Task.FromResult(false);
  }

  private sealed class ManualTimeProvider(DateTimeOffset now) : TimeProvider
  {
    private DateTimeOffset _utcNow = now;

    public override DateTimeOffset GetUtcNow() => _utcNow;
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    public override long GetTimestamp() => _utcNow.UtcTicks;

    public void Advance(TimeSpan by) => _utcNow += by;
  }
}
