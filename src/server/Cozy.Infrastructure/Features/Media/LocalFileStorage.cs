namespace Cozy.Infrastructure.Features.Media;

using Cozy.Application.Abstractions;
using Cozy.Application.Common.Diagnostics;

public sealed class LocalFileStorage : IFileStorage
{
  private readonly string root;

  public LocalFileStorage(IConfiguration configuration)
  {
    root = Path.GetFullPath(configuration["Media:Root"] ?? Path.Combine(
      Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cozy", "Media"));
    Directory.CreateDirectory(root);
  }

  private string Resolve(string key)
  {
    if (string.IsNullOrWhiteSpace(key) || Path.IsPathRooted(key) || key.Contains('\\') ||
        key.Split('/').Any(part => part.Length == 0 || part is "." or ".." ||
          part.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not '-' and not '_' and not '.')))
    {
      throw new ArgumentException("Invalid media key.", nameof(key));
    }

    var path = Path.GetFullPath(Path.Combine(root, key));
    var current = new DirectoryInfo(root);
    if ((current.Attributes & FileAttributes.ReparsePoint) != 0)
    {
      throw new IOException("Media root must not be a symbolic link.");
    }
    foreach (var part in key.Split('/').SkipLast(1))
    {
      current = new DirectoryInfo(Path.Combine(current.FullName, part));
      if (current.Exists && (current.Attributes & FileAttributes.ReparsePoint) != 0)
      {
        throw new IOException("Media directories must not be symbolic links.");
      }
    }
    if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
    {
      throw new IOException("Media files must not be symbolic links.");
    }
    return path;
  }

  public async Task SaveAsync(string key, Stream content, long maximumBytes, CancellationToken ct)
  {
    using var activity = CozyDiagnostics.StartOperation("media.storage.save");
    try
    {
      await SaveFileAsync(key, content, maximumBytes, ct);
      CozyDiagnostics.SetOutcome(activity, CozyDiagnostics.Success);
    }
    catch (Exception exception)
    {
      CozyDiagnostics.SetOutcome(activity, CozyDiagnostics.ExceptionOutcome(exception, ct));
      throw;
    }
  }

  private async Task SaveFileAsync(string key, Stream content, long maximumBytes, CancellationToken ct)
  {
    ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumBytes);
    var target = Resolve(key);
    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
    var temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
    try
    {
      await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
        81920, FileOptions.Asynchronous))
      {
        var buffer = new byte[81920];
        long total = 0;
        int read;
        while ((read = await content.ReadAsync(buffer, ct)) > 0)
        {
          total += read;
          if (total > maximumBytes)
          {
            throw new IOException("Media exceeds the upload size limit.");
          }
          await output.WriteAsync(buffer.AsMemory(0, read), ct);
        }
        await output.FlushAsync(ct);
      }
      ct.ThrowIfCancellationRequested();
      File.Move(temporary, target, overwrite: true);
    }
    finally
    {
      File.Delete(temporary);
    }
  }

  public Task<Stream?> OpenReadAsync(string key, CancellationToken ct)
  {
    return Observe("media.storage.open", () =>
    {
      ct.ThrowIfCancellationRequested();
      var path = Resolve(key);
      Stream? stream = File.Exists(path) ? File.OpenRead(path) : null;
      return Task.FromResult(stream);
    }, ct);
  }

  public Task DeleteAsync(string key, CancellationToken ct)
  {
    return Observe("media.storage.delete", () =>
    {
      ct.ThrowIfCancellationRequested();
      File.Delete(Resolve(key));
      return Task.CompletedTask;
    }, ct);
  }

  public Task CleanupTemporaryAsync(DateTimeOffset olderThan, CancellationToken ct)
    => Observe("media.storage.cleanup", () =>
    {
      CleanupTemporaryFiles(olderThan, ct);
      return Task.CompletedTask;
    }, ct);

  private void CleanupTemporaryFiles(DateTimeOffset olderThan, CancellationToken ct)
  {
    // Never follow reparse points while sweeping crash-abandoned atomic-write files.
    _ = Resolve("cleanup-root-check");
    var options = new EnumerationOptions
    {
      RecurseSubdirectories = true,
      AttributesToSkip = FileAttributes.ReparsePoint,
      IgnoreInaccessible = false
    };
    var removed = 0;
    foreach (var path in Directory.EnumerateFiles(root, "*.tmp", options))
    {
      ct.ThrowIfCancellationRequested();
      if (File.GetLastWriteTimeUtc(path) >= olderThan.UtcDateTime)
      {
        continue;
      }
      var key = Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/');
      File.Delete(Resolve(key));
      if (++removed >= 100)
      {
        break;
      }
    }
  }

  private static T Observe<T>(string operation, Func<T> action, CancellationToken ct)
  {
    using var activity = CozyDiagnostics.StartOperation(operation);
    try
    {
      var result = action();
      CozyDiagnostics.SetOutcome(activity, CozyDiagnostics.Success);
      return result;
    }
    catch (Exception exception)
    {
      CozyDiagnostics.SetOutcome(activity, CozyDiagnostics.ExceptionOutcome(exception, ct));
      throw;
    }
  }
}
