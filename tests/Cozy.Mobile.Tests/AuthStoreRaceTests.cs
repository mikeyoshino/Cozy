namespace Cozy.Mobile.Tests;

using System.Net;
using System.Text;
using Cozy.Mobile.Core.Auth;
using Xunit;

public sealed class AuthStoreRaceTests
{
  private static CancellationToken Ct => TestContext.Current.CancellationToken;

  [Fact]
  public async Task ClearIfCurrent_clears_only_when_expected_token_matches()
  {
    var store = new InMemoryAuthStore();
    await store.SetTokenAsync("active");

    Assert.False(await store.ClearIfCurrentAsync("other"));
    Assert.Equal("active", await store.GetTokenAsync());
    Assert.True(await store.ClearIfCurrentAsync("active"));
    Assert.Null(await store.GetTokenAsync());
  }

  [Fact]
  public async Task Changed_event_fires_without_token_payload()
  {
    var store = new InMemoryAuthStore();
    var raised = 0;
    store.Changed += (_, _) => raised++;

    await store.SetTokenAsync("a");
    await store.ClearAsync();

    Assert.Equal(2, raised);
  }

  [Fact]
  public async Task Bearer_handler_anonymous_401_must_not_erase_existing_token()
  {
    var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var store = new InMemoryAuthStore();
    var handler = new BearerTokenHandler(store)
    {
      InnerHandler = new StubHandler(async _ =>
      {
        await gate.Task;
        return new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
          Content = new StringContent("""{"success":false,"code":101}""", Encoding.UTF8, "application/json")
        };
      })
    };
    using var client = new HttpClient(handler) { BaseAddress = new Uri("http://localhost") };

    var requestTask = client.GetAsync("/api/v1/auth/email/login", Ct);
    await store.SetTokenAsync("fresh-session");
    gate.TrySetResult();
    await requestTask;

    Assert.Equal("fresh-session", await store.GetTokenAsync());
  }

  [Fact]
  public async Task Bearer_handler_late_401_clears_only_token_that_was_sent()
  {
    var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var store = new InMemoryAuthStore();
    await store.SetTokenAsync("token-old");
    var handler = new BearerTokenHandler(store)
    {
      InnerHandler = new StubHandler(async _ =>
      {
        await gate.Task;
        return new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
          Content = new StringContent("""{"success":false,"code":101}""", Encoding.UTF8, "application/json")
        };
      })
    };
    using var client = new HttpClient(handler) { BaseAddress = new Uri("http://localhost") };

    var requestTask = client.GetAsync("/api/v1/me", Ct);
    await store.SetTokenAsync("token-new");
    gate.TrySetResult();
    await requestTask;

    Assert.Equal("token-new", await store.GetTokenAsync());
  }

  private sealed class StubHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
  {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => send(request);
  }
}
