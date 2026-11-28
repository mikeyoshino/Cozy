namespace Cozy.Mobile.Core.Social;

using System.Globalization;
using System.Resources;
using Cozy.Contracts.Features.Chat;
using Cozy.Contracts.Features.Parties;
using Cozy.Contracts.Features.Profiles;
using Cozy.Contracts.Features.Push;

public static class SocialText
{
  private static readonly ResourceManager Resources = new("Cozy.Mobile.Core.Social.SocialStrings", typeof(SocialText).Assembly);
  public static string Get(string key) => Resources.GetString(key, CultureInfo.CurrentUICulture) ?? key;
  public static string Title => Get("social.title");
  public static string Tagline => Get("social.tagline");
  public static string Chat => Get("social.chat");
  public static string Friends => Get("social.friends");
  public static string Party => Get("social.party");
  public static string Format(string key, params object?[] args) => string.Format(CultureInfo.CurrentCulture, Get(key), args);
  public static string State(string? state) => Get("social.state." + (state?.ToLowerInvariant() switch
  {
    "open" or "pending" or "approved" or "rejected" or "withdrawn" or "removed" or "left" or "ended" or "cancelled" or "canceled" or "full" or "host" => state.ToLowerInvariant(),
    _ => "unknown"
  }));
  public static string Error(int? status, int code = 0) => Get(code switch
  {
    (int)ChatErrorCode.IntroductionWaiting => "social.introduction_wait",
    (int)ChatErrorCode.IntroductionTextOnly => "social.introduction_text",
    (int)ChatErrorCode.AttachmentUnavailable => "social.attachment_unavailable",
    (int)ChatErrorCode.ReadSequenceInvalid => "social.error.conflict",
    (int)PartiesErrorCode.PartyNotFound => "social.party_unavailable",
    (int)PartiesErrorCode.PartyClosed => "social.party_closed",
    (int)PartiesErrorCode.PartyFull => "social.state.full",
    (int)PartiesErrorCode.AgeIneligible => "social.party_age_ineligible",
    (int)ProfilesErrorCode.ProfileIncomplete => "social.profile_incomplete",
    (int)ProfilesErrorCode.InvalidGenre => "social.invalid_genres",
    (int)PushErrorCode.PushUnconfigured => "social.push.unconfigured",
    _ => status switch
  {
    401 => "social.error.sign_in",
    403 or 404 => "social.access_revoked",
    409 => "social.error.conflict",
    400 or 422 => "social.error.validation",
    429 => "social.error.rate",
    _ => "social.error.retry"
  }
  });
}
