namespace Cozy.Mobile.Core.Auth;

using System.Net;
using System.Net.Http.Headers;

/// <summary>Adds the bearer token to every request and drops it when the API says 401.</summary>
public sealed class BearerTokenHandler(IAuthStore authStore) : DelegatingHandler
{
  protected override async Task<HttpResponseMessage> SendAsync(
    HttpRequestMessage request,
    CancellationToken cancellationToken)
  {
    var token = await authStore.GetTokenAsync().ConfigureAwait(false);
    var sentToken = string.IsNullOrWhiteSpace(token) ? null : token;

    if (sentToken is not null)
    {
      request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", sentToken);
    }

    var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);

    if (response.StatusCode == HttpStatusCode.Unauthorized && sentToken is not null)
    {
      await authStore.ClearIfCurrentAsync(sentToken).ConfigureAwait(false);
    }

    return response;
  }
}
