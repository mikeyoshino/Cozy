namespace Cozy.Contracts.Features.Profiles;

public sealed record RetryPublicProfilePhoto(long ExpectedVersion);

public static class ProfilePhotoRoutes
{
  private const string Base = "api/v1/profiles/me/photos";
  public const string Create = Base + "/uploads";
  public const string CreateName = "profiles.photos.create-upload";
  public const string Upload = Base + "/{id:guid}/content";
  public const string UploadName = "profiles.photos.upload";
  public const string Complete = Base + "/{id:guid}/complete";
  public const string CompleteName = "profiles.photos.complete";
  public const string Status = Base + "/{id:guid}/status";
  public const string StatusName = "profiles.photos.status";
  public const string Retry = Base + "/{id:guid}/retry";
  public const string RetryName = "profiles.photos.retry";
  public const string Publish = Base + "/{id:guid}/publish";
  public const string PublishName = "profiles.photos.publish";
  public const string Remove = Base + "/{id:guid}";
  public const string RemoveName = "profiles.photos.remove";
  public const string Content = "api/v1/profiles/photos/{id:guid}/content";
  public const string ContentName = "profiles.photos.content";
}
