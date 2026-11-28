namespace Cozy.Infrastructure.Features.Chat;

public sealed class SocialWriteQuotaOptions
{
  public long SendLimit { get; set; } = 60;
  public long IntroLimit { get; set; } = 10;
  public long UploadLimit { get; set; } = 100;
}
