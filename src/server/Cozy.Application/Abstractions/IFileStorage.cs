namespace Cozy.Application.Abstractions;

public interface IFileStorage
{
  Task SaveAsync(string key, Stream content, long maximumBytes, CancellationToken ct);
  Task<Stream?> OpenReadAsync(string key, CancellationToken ct);
  Task DeleteAsync(string key, CancellationToken ct);
  Task CleanupTemporaryAsync(DateTimeOffset olderThan, CancellationToken ct);
}
