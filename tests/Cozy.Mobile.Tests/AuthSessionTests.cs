namespace Cozy.Mobile.Tests;

using Cozy.Contracts.Features.Identity;
using Cozy.Contracts.Features.Identity.GetMe;
using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Core.Auth;
using Cozy.Mobile.Tests.Fakes;
using Xunit;

public sealed class AuthSessionTests
{
  private static CancellationToken Ct => TestContext.Current.CancellationToken;

  [Fact]
  public async Task Restore_without_token_returns_signed_out()
  {
    var api = new FakeCozyApi();
    var manager = new AuthSessionManager(api, new InMemoryAuthStore());

    var result = await manager.RestoreAsync(Ct);

    Assert.Equal(SessionRestoreState.SignedOut, result.State);
  }

  [Fact]
  public async Task Restore_with_valid_profile_returns_authenticated()
  {
    var store = new InMemoryAuthStore();
    await store.SetTokenAsync("token");
    var api = new FakeCozyApi { MeResult = ApiResult<GetMeResponse>.Ok(FakeCozyApiAuthExtensions.Me("Member")) };
    var manager = new AuthSessionManager(api, store);

    var result = await manager.RestoreAsync(Ct);

    Assert.Equal(SessionRestoreState.Authenticated, result.State);
    Assert.Equal("Member", result.User!.DisplayName);
    Assert.Equal("token", result.AuthenticatedToken);
  }

  [Fact]
  public async Task Restore_401_clears_current_token_and_signs_out()
  {
    var store = new InMemoryAuthStore();
    await store.SetTokenAsync("expired");
    var api = new FakeCozyApi { MeResult = ApiResult<GetMeResponse>.Fail(401, "Unauthorized", httpStatus: 401) };
    var manager = new AuthSessionManager(api, store);

    var result = await manager.RestoreAsync(Ct);

    Assert.Equal(SessionRestoreState.SignedOut, result.State);
    Assert.Null(await store.GetTokenAsync());
  }

  [Fact]
  public async Task Restore_typed_user_not_found_clears_and_signs_out()
  {
    var store = new InMemoryAuthStore();
    await store.SetTokenAsync("expired");
    var api = new FakeCozyApi
    {
      MeResult = ApiResult<GetMeResponse>.Fail((int)IdentityErrorCode.UserNotFound, "missing", httpStatus: 404)
    };
    var manager = new AuthSessionManager(api, store);

    var result = await manager.RestoreAsync(Ct);

    Assert.Equal(SessionRestoreState.SignedOut, result.State);
    Assert.Null(await store.GetTokenAsync());
  }

  [Fact]
  public async Task Restore_arbitrary_404_is_retry_required_and_keeps_token()
  {
    var store = new InMemoryAuthStore();
    await store.SetTokenAsync("token");
    var api = new FakeCozyApi { MeResult = ApiResult<GetMeResponse>.Fail(404, "venue not found", httpStatus: 404) };
    var manager = new AuthSessionManager(api, store);

    var result = await manager.RestoreAsync(Ct);

    Assert.Equal(SessionRestoreState.RetryRequired, result.State);
    Assert.Equal("token", await store.GetTokenAsync());
  }

  [Theory]
  [InlineData(500)]
  [InlineData(503)]
  public async Task Restore_5xx_is_retry_required_and_keeps_token(int status)
  {
    var store = new InMemoryAuthStore();
    await store.SetTokenAsync("token");
    var api = new FakeCozyApi { MeResult = ApiResult<GetMeResponse>.Fail(status, "temporary", httpStatus: status) };
    var manager = new AuthSessionManager(api, store);

    var result = await manager.RestoreAsync(Ct);

    Assert.Equal(SessionRestoreState.RetryRequired, result.State);
    Assert.Equal("token", await store.GetTokenAsync());
  }

  [Fact]
  public async Task Restore_network_failure_is_retry_required_and_keeps_token()
  {
    var store = new InMemoryAuthStore();
    await store.SetTokenAsync("token");
    var api = new FakeCozyApi
    {
      GetMeHandler = _ => throw new HttpRequestException("offline")
    };
    var manager = new AuthSessionManager(api, store);

    var result = await manager.RestoreAsync(Ct);

    Assert.Equal(SessionRestoreState.RetryRequired, result.State);
    Assert.Equal("token", await store.GetTokenAsync());
  }

  [Fact]
  public async Task Restore_network_failure_returns_superseded_when_token_changes_while_request_is_inflight()
  {
    var store = new InMemoryAuthStore();
    await store.SetTokenAsync("token-old");
    var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var api = new FakeCozyApi
    {
      GetMeHandler = async _ =>
      {
        await gate.Task;
        throw new HttpRequestException("offline");
      }
    };
    var manager = new AuthSessionManager(api, store);
    var restore = manager.RestoreAsync(Ct);
    await store.SetTokenAsync("token-new");
    gate.TrySetResult();

    var result = await restore;

    Assert.Equal(SessionRestoreState.Superseded, result.State);
    Assert.Equal("token-new", await store.GetTokenAsync());
  }

  [Fact]
  public async Task Restore_network_failure_returns_signed_out_when_token_is_cleared_while_request_is_inflight()
  {
    var store = new InMemoryAuthStore();
    await store.SetTokenAsync("token-old");
    var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var api = new FakeCozyApi
    {
      GetMeHandler = async _ =>
      {
        await gate.Task;
        throw new HttpRequestException("offline");
      }
    };
    var manager = new AuthSessionManager(api, store);
    var restore = manager.RestoreAsync(Ct);
    await store.ClearAsync();
    gate.TrySetResult();

    var result = await restore;

    Assert.Equal(SessionRestoreState.SignedOut, result.State);
    Assert.Null(await store.GetTokenAsync());
  }

  [Fact]
  public async Task Restore_retry_message_uses_translation_key_fallback_for_raw_server_message()
  {
    var store = new InMemoryAuthStore();
    await store.SetTokenAsync("token");
    var api = new FakeCozyApi { MeResult = ApiResult<GetMeResponse>.Fail(503, "temporary outage", httpStatus: 503) };
    var manager = new AuthSessionManager(api, store);

    var result = await manager.RestoreAsync(Ct);

    Assert.Equal(SessionRestoreState.RetryRequired, result.State);
    Assert.Equal("auth.error.network.unavailable", result.Message);
  }

  [Fact]
  public async Task Restore_retry_message_preserves_typed_translation_key_from_server()
  {
    var store = new InMemoryAuthStore();
    await store.SetTokenAsync("token");
    var api = new FakeCozyApi { MeResult = ApiResult<GetMeResponse>.Fail(503, "auth.error.session.retry", httpStatus: 503) };
    var manager = new AuthSessionManager(api, store);

    var result = await manager.RestoreAsync(Ct);

    Assert.Equal(SessionRestoreState.RetryRequired, result.State);
    Assert.Equal("auth.error.session.retry", result.Message);
  }

  [Fact]
  public async Task Restore_returns_superseded_when_token_changes_during_request()
  {
    var store = new InMemoryAuthStore();
    await store.SetTokenAsync("old-token");
    var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var api = new FakeCozyApi
    {
      GetMeHandler = async _ =>
      {
        await gate.Task;
        return ApiResult<GetMeResponse>.Fail(401, "Unauthorized", httpStatus: 401);
      }
    };
    var manager = new AuthSessionManager(api, store);
    var restore = manager.RestoreAsync(Ct);
    await store.SetTokenAsync("new-token");
    gate.TrySetResult();

    var result = await restore;

    Assert.Equal(SessionRestoreState.Superseded, result.State);
    Assert.Equal("new-token", await store.GetTokenAsync());
  }

  [Fact]
  public async Task Restore_is_signed_out_when_same_token_was_invalidated_before_401_is_processed()
  {
    var store = new InMemoryAuthStore();
    await store.SetTokenAsync("old-token");
    var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var api = new FakeCozyApi
    {
      GetMeHandler = async _ =>
      {
        await gate.Task;
        return ApiResult<GetMeResponse>.Fail(401, "Unauthorized", httpStatus: 401);
      }
    };
    var manager = new AuthSessionManager(api, store);
    var restore = manager.RestoreAsync(Ct);
    await store.ClearIfCurrentAsync("old-token");
    gate.TrySetResult();

    var result = await restore;

    Assert.Equal(SessionRestoreState.SignedOut, result.State);
    Assert.Null(await store.GetTokenAsync());
  }

  [Fact]
  public async Task Accept_clears_issued_token_when_cancelled_after_write()
  {
    var store = new InMemoryAuthStore();
    var api = new FakeCozyApi();
    var manager = new AuthSessionManager(api, store);
    using var source = new CancellationTokenSource();
    store.Changed += (_, _) => source.Cancel();

    var accepted = await manager.AcceptAsync(FakeCozyApiAuthExtensions.Session("issued"), source.Token);

    Assert.False(accepted);
    Assert.Null(await store.GetTokenAsync());
  }

  [Fact]
  public async Task Accept_returns_false_without_event_when_token_is_replaced_before_publish()
  {
    var store = new InMemoryAuthStore();
    var api = new FakeCozyApi();
    var manager = new AuthSessionManager(api, store);
    var replaced = 0;
    store.Changed += (_, _) =>
    {
      if (Interlocked.Exchange(ref replaced, 1) == 0)
      {
        store.SetTokenAsync("token-new").GetAwaiter().GetResult();
      }
    };
    var acceptedEvents = 0;
    manager.AcceptedSession += (_, _) => acceptedEvents++;

    var accepted = await manager.AcceptAsync(FakeCozyApiAuthExtensions.Session("token-old"), Ct);

    Assert.False(accepted);
    Assert.Equal(0, acceptedEvents);
    Assert.Equal("token-new", await store.GetTokenAsync());
  }
}
