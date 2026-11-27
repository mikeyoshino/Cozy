namespace Cozy.User.App.Features.Bookings;

using Cozy.User.App.Features.Authentication;

internal static class NightSignIn
{
  internal static async Task<bool> ShowAsync(Page page)
  {
    _ = page;
    await AuthRootCoordinator.RequestAuthGateAsync();
    return false;
  }
}
