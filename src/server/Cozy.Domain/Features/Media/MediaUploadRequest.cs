namespace Cozy.Domain.Features.Media;

public sealed class MediaUploadRequest
{
  public Guid OwnerId { get; set; }
  public string Key { get; set; } = string.Empty;
  public string RequestHash { get; set; } = string.Empty;
  public Guid MediaId { get; set; }
}
