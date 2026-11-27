namespace Cozy.Domain.Features.Media;

public sealed class MediaVariant
{
  public Guid MediaId { get; set; }
  public string Type { get; set; } = string.Empty;
  public int Version { get; set; } = 1;
  public string Provider { get; set; } = "Local";
  public string Key { get; set; } = string.Empty;
  public int Width { get; set; }
  public int Height { get; set; }
  public long Bytes { get; set; }
}

public sealed class MediaOutboxMessage
{
  public Guid Id { get; set; } = Guid.NewGuid();
  public Guid MediaId { get; set; }
  public string EventType { get; set; } = string.Empty;
  public string? TraceParent { get; set; }
  public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
  public DateTimeOffset? PublishedAt { get; set; }
  public int Attempts { get; set; }
}
