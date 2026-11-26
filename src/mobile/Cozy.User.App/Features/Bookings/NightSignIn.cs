namespace Cozy.User.App.Features.Bookings;

using Cozy.Mobile.Shared;
using Cozy.User.App.Features.Profile;
using static NightUi;

internal static class NightSignIn
{
  internal static async Task<bool> ShowAsync(Page page)
  {
    var profile = ServiceHelper.Get<ProfileViewModel>();
    var phone = await page.DisplayPromptAsync(T("SignIn"), T("Phone"), T("Continue"), T("Back"),
      keyboard: Keyboard.Telephone, initialValue: profile.PhoneNumber);
    if (string.IsNullOrWhiteSpace(phone))
    {
      return false;
    }

    profile.PhoneNumber = phone.Trim();
    await profile.SignInAsync();
    if (profile.HasError)
    {
      await page.DisplayAlertAsync(T("SignIn"), profile.Error, T("Close"));
    }

    return profile.IsSignedIn;
  }
}
