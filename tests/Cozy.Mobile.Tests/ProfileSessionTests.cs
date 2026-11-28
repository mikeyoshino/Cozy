namespace Cozy.Mobile.Tests;

using Xunit;
using Cozy.Contracts.Features.Identity.GetMe;
using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Core.Auth;
using Cozy.Mobile.Tests.Fakes;
using Cozy.User.App.Features.Profile;
using Cozy.Contracts.Features.Genres.GetGenres;

public sealed class ProfileSessionTests
{
  [Fact]
  public async Task ReturningAfterTokenExpiresShowsSignInAgain()
  {
    var store = new InMemoryAuthStore();
    await store.SetTokenAsync("session");
    var api = new FakeCozyApi { MeResult = ApiResult<GetMeResponse>.Ok(new(Guid.NewGuid(), "+66811111111", "Member", "Customer", true)) };
    var manager = new AuthSessionManager(api, store);
    using var model = new ProfileViewModel(api, new ProfilePreferencesTests.ProfileApiFake(
      ProfilePreferencesTests.Profile() with { UserId = api.MeResult.Data!.Id }), store, manager);
    await model.OnAppearingAsync();
    Assert.True(model.IsSignedIn);
    api.MeResult = ApiResult<GetMeResponse>.Fail(401, "Unauthorized", httpStatus: 401);
    await model.OnAppearingAsync();
    Assert.True(model.IsSignedOut);
    Assert.Null(model.DisplayName);
  }

  [Fact]
  public async Task TransientServerFailureDoesNotSignOutKnownMember()
  {
    var store = new InMemoryAuthStore();
    await store.SetTokenAsync("session");
    var api = new FakeCozyApi { MeResult = ApiResult<GetMeResponse>.Ok(new(Guid.NewGuid(), "+66811111111", "Member", "Customer", true)) };
    var manager = new AuthSessionManager(api, store);
    using var model = new ProfileViewModel(api, new ProfilePreferencesTests.ProfileApiFake(
      ProfilePreferencesTests.Profile() with { UserId = api.MeResult.Data!.Id }), store, manager);
    await model.OnAppearingAsync();
    api.MeResult = ApiResult<GetMeResponse>.Fail(503, "Unavailable", httpStatus: 503);
    await model.OnAppearingAsync();
    Assert.True(model.IsSignedIn);
    Assert.Equal("Member", model.DisplayName);
  }

  [Fact]
  public async Task Profile_summary_uses_own_name_bio_real_genres_and_visible_profile_outage()
  {
    var store = new InMemoryAuthStore();
    await store.SetTokenAsync("session");
    var own = ProfilePreferencesTests.Profile();
    var api = new FakeCozyApi
    {
      MeResult = ApiResult<GetMeResponse>.Ok(new(own.UserId, "+66811111111", "Identity name", "Customer", true)),
      GenresResult = ApiResult<GetGenresResponse>.Ok(new([new(own.GenreIds[0], "actual", "Actual genre")]))
    };
    var profiles = new ProfilePreferencesTests.ProfileApiFake(own);
    using var manager = new AuthSessionManager(api, store);
    using var summary = new ProfileViewModel(api, profiles, store, manager);
    await (Task)summary.OnAppearingAsync();
    Assert.Equal("Member", summary.DisplayName);
    Assert.Equal("Real bio", (string)summary.Bio);
    Assert.Equal(["Actual genre"], (IEnumerable<string>)summary.GenreNames);
    profiles.Get = _ => throw new HttpRequestException("offline");
    await (Task)summary.OnAppearingAsync();
    Assert.True((bool)summary.IsSignedIn);
    Assert.True((bool)summary.HasError);
    Assert.Equal("session", await store.GetTokenAsync());
  }

  [Fact]
  public async Task Logout_while_profile_summary_loads_clears_private_state_and_ignores_response()
  {
    var store = new InMemoryAuthStore();
    await store.SetTokenAsync("session");
    var own = ProfilePreferencesTests.Profile();
    var api = new FakeCozyApi { MeResult = ApiResult<GetMeResponse>.Ok(new(own.UserId, "+66811111111", "Member", "Customer", true)) };
    var slow = new TaskCompletionSource<ApiResult<Cozy.Contracts.Features.Profiles.OwnProfileDto>>(TaskCreationOptions.RunContinuationsAsynchronously);
    var profiles = new ProfilePreferencesTests.ProfileApiFake(own) { Get = _ => slow.Task };
    using var manager = new AuthSessionManager(api, store);
    using var summary = new ProfileViewModel(api, profiles, store, manager);
    var loading = (Task)summary.OnAppearingAsync();
    await store.ClearAsync();
    slow.SetResult(ApiResult<Cozy.Contracts.Features.Profiles.OwnProfileDto>.Ok(own));
    await loading;
    Assert.True((bool)summary.IsSignedOut);
    Assert.Null((string?)summary.DisplayName);
    Assert.Equal("", (string)summary.Bio);
    Assert.Empty((IEnumerable<string>)summary.GenreNames);
  }

  [Fact]
  public async Task Logout_from_old_profile_cannot_clear_replacement_session()
  {
    var store = new DelayedLogoutStore();
    await store.SetTokenAsync("session");
    var own = ProfilePreferencesTests.Profile();
    var api = new FakeCozyApi { MeResult = ApiResult<GetMeResponse>.Ok(new(own.UserId, null, "Member", "Customer", true)) };
    var profiles = new ProfilePreferencesTests.ProfileApiFake(own);
    using var manager = new AuthSessionManager(api, store);
    using var model = new ProfileViewModel(api, profiles, store, manager);
    await model.OnAppearingAsync();
    var logout = model.LogoutAsync();
    await store.SetTokenAsync("other");
    profiles.Own = own with { UserId = Guid.NewGuid(), DisplayName = "Other member" };
    api.MeResult = ApiResult<GetMeResponse>.Ok(new(profiles.Own.UserId, null, "Other member", "Customer", true));
    await model.OnAppearingAsync();
    store.Release.SetResult();
    await logout;
    Assert.Equal("other", await store.GetTokenAsync());
    Assert.Equal("Other member", model.DisplayName);
    Assert.True(model.IsSignedIn);
  }

  [Fact]
  public async Task Unexpected_profile_summary_fault_propagates_without_retry_or_logout()
  {
    var store = new InMemoryAuthStore();
    await store.SetTokenAsync("session");
    var own = ProfilePreferencesTests.Profile();
    var api = new FakeCozyApi { MeResult = ApiResult<GetMeResponse>.Ok(new(own.UserId, null, "Member", "Customer", true)) };
    var fault = new InvalidOperationException("programming fault");
    var profiles = new ProfilePreferencesTests.ProfileApiFake(own) { Get = _ => throw fault };
    using var manager = new AuthSessionManager(api, store);
    using var model = new ProfileViewModel(api, profiles, store, manager);
    Assert.Same(fault, await Assert.ThrowsAsync<InvalidOperationException>(model.OnAppearingAsync));
    Assert.Null(model.Error);
    Assert.False(model.IsBusy);
    Assert.Equal("session", await store.GetTokenAsync());
  }

  [Fact]
  public async Task Unexpected_logout_fault_propagates_without_retry_fallback()
  {
    var fault = new InvalidOperationException("programming fault");
    var store = new ProgrammingFaultStore(fault);
    var api = new FakeCozyApi();
    using var manager = new AuthSessionManager(api, store);
    using var model = new ProfileViewModel(api, new ProfilePreferencesTests.ProfileApiFake(ProfilePreferencesTests.Profile()), store, manager);
    Assert.Same(fault, await Assert.ThrowsAsync<InvalidOperationException>(model.LogoutAsync));
    Assert.Null(model.Error);
  }

  private sealed class ProgrammingFaultStore(Exception fault) : IAuthStore
  {
    public event EventHandler? Changed { add { } remove { } }
    public Task<string?> GetTokenAsync() => throw fault;
    public Task SetTokenAsync(string token) => throw new NotSupportedException();
    public Task ClearAsync() => throw new NotSupportedException();
    public Task<bool> ClearIfCurrentAsync(string expectedToken) => throw new NotSupportedException();
  }

  private sealed class DelayedLogoutStore : IAuthStore
  {
    private readonly InMemoryAuthStore _inner = new();
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public event EventHandler? Changed { add => _inner.Changed += value; remove => _inner.Changed -= value; }
    public Task<string?> GetTokenAsync() => _inner.GetTokenAsync();
    public Task SetTokenAsync(string token) => _inner.SetTokenAsync(token);
    public async Task ClearAsync() { await Release.Task; await _inner.ClearAsync(); }
    public async Task<bool> ClearIfCurrentAsync(string expectedToken) { await Release.Task; return await _inner.ClearIfCurrentAsync(expectedToken); }
  }
}
