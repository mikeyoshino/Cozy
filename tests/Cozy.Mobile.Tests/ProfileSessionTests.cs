namespace Cozy.Mobile.Tests;

using Xunit;
using Cozy.Contracts.Features.Identity.GetMe;
using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Core.Auth;
using Cozy.Mobile.Tests.Fakes;
using Cozy.User.App.Features.Profile;

public sealed class ProfileSessionTests
{
  [Fact]
  public async Task ReturningAfterTokenExpiresShowsSignInAgain()
  {
    var store = new InMemoryAuthStore();
    await store.SetTokenAsync("session");
    var api = new FakeCozyApi { MeResult = ApiResult<GetMeResponse>.Ok(new(Guid.NewGuid(), "+66811111111", "Member", "Customer", true)) };
    var manager = new AuthSessionManager(api, store);
    var model = new ProfileViewModel(api, store, manager);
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
    var model = new ProfileViewModel(api, store, manager);
    await model.OnAppearingAsync();
    api.MeResult = ApiResult<GetMeResponse>.Fail(503, "Unavailable", httpStatus: 503);
    await model.OnAppearingAsync();
    Assert.True(model.IsSignedIn);
    Assert.Equal("Member", model.DisplayName);
  }
}
