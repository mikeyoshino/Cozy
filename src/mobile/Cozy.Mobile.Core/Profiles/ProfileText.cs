namespace Cozy.Mobile.Core.Profiles;

using System.Globalization;
using System.Resources;

public static class ProfileText
{
  private static readonly ResourceManager Resources = new("Cozy.Mobile.Core.Profiles.ProfileStrings", typeof(ProfileText).Assembly);
  public static string Get(string key) => Resources.GetString(key, CultureInfo.CurrentUICulture) ?? key;
  public static string Title => Get("profile.title");
  public static string Complete => Get("profile.complete");
  public static string Edit => Get("profile.edit");
  public static string Name => Get("profile.name");
  public static string Bio => Get("profile.bio");
  public static string BirthDate => Get("profile.birth_date");
  public static string BirthDatePrivacy => Get("profile.birth_date.privacy");
  public static string ClearDate => Get("profile.birth_date.clear");
  public static string Genres => Get("profile.genres");
  public static string Save => Get("profile.save");
  public static string Retry => Get("profile.retry");
  public static string Reload => Get("profile.reload");
  public static string Cancel => Get("profile.cancel");
  public static string CancelWork => Get("profile.cancel_work");
  public static string SignOut => Get("profile.sign_out");
  public static string EmptyPhotos => Get("profile.photos.empty");
  public static string AvatarMetadata => Get("profile.avatar.metadata");
  public static string NoAvatar => Get("profile.avatar.empty");
  public static string PhotosMetadata => Get("profile.photos.metadata");
}
