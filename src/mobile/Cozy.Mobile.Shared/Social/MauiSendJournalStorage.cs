namespace Cozy.Mobile.Shared.Social;

using System.Security.Cryptography;
using Cozy.Mobile.Core.Social;

public sealed class MauiSendJournalStorage : ISendJournalStorage
{
  public async Task<byte[]> KeyAsync(Guid account, CancellationToken ct)
  {
    try
    {
      ct.ThrowIfCancellationRequested();
      var name = $"cozy.social.journal.key.{account:N}";
      var stored = await SecureStorage.Default.GetAsync(name);
      ct.ThrowIfCancellationRequested();
      if (stored is not null) return Convert.FromBase64String(stored);
      try
      {
        _ = File.GetAttributes(PathFor(account));
        throw new CryptographicException("The original secure draft key is unavailable.");
      }
      catch (FileNotFoundException) { }
      catch (DirectoryNotFoundException) { }
      var key = RandomNumberGenerator.GetBytes(32);
      await SecureStorage.Default.SetAsync(name, Convert.ToBase64String(key));
      ct.ThrowIfCancellationRequested();
      return key;
    }
    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException)
    { throw new SendJournalStorageException(exception); }
    catch (FormatException exception) { throw new CryptographicException("The secure draft key is invalid.", exception); }
#if ANDROID
    catch (Java.Security.GeneralSecurityException exception) { throw new SendJournalStorageException(exception); }
    catch (Java.Lang.SecurityException exception) { throw new SendJournalStorageException(exception); }
#endif
#if IOS
    catch (Foundation.NSErrorException exception) { throw new SendJournalStorageException(exception); }
#endif
  }
  private static string PathFor(Guid account) => Path.Combine(FileSystem.AppDataDirectory, "social-journal", $"{account:N}.bin");
  public async Task<byte[]?> ReadAsync(Guid account, CancellationToken ct)
  {
    try { return await File.ReadAllBytesAsync(PathFor(account), ct); }
    catch (FileNotFoundException) { return null; }
    catch (DirectoryNotFoundException) { return null; }
    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
    { throw new SendJournalStorageException(exception); }
  }
  public async Task WriteAsync(Guid account, byte[] ciphertext, CancellationToken ct)
  {
    try
    {
      var path = PathFor(account);
      Directory.CreateDirectory(Path.GetDirectoryName(path)!);
      var staging = $"{path}.new";
      await using (var file = new FileStream(staging, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
      {
        await file.WriteAsync(ciphertext, ct);
        await file.FlushAsync(ct);
        file.Flush(true);
      }
      ct.ThrowIfCancellationRequested();
      File.Move(staging, path, true);
    }
    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
    { throw new SendJournalStorageException(exception); }
  }
}
