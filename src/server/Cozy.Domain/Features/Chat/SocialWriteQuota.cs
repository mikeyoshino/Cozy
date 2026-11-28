namespace Cozy.Domain.Features.Chat;

using Cozy.Domain.Features.Identity;

public enum SocialWriteOperation { Send, Intro, Upload }

public sealed class SocialWriteQuota
{
  public UserId UserId { get; private set; }
  public SocialWriteOperation Operation { get; private set; }
  public DateTimeOffset BucketStart { get; private set; }
  public long Count { get; private set; }
}
