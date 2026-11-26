namespace Cozy.Infrastructure.Features.Artists;

using System.Security.Cryptography;
using Cozy.Application.Features.Gigs;

public sealed class ArtistImageStore(IConfiguration configuration) : IArtistImageReader
{
  private readonly string root = Path.GetFullPath(configuration["ArtistMedia:Root"] ?? Path.Combine("Cozy", "ArtistMedia"),
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify));

  public static string FileName(byte[] content, string extension) =>
    $"{Convert.ToHexStringLower(SHA256.HashData(content))}.{extension}";

  public static string ImageUrl(Guid venueId, string fileName) => $"/media/artists/{venueId:N}/{fileName}";

  public static bool IsVenueImageUrl(Guid venueId, string url)
  {
    var prefix = ImageUrl(venueId, string.Empty);
    return url.StartsWith(prefix, StringComparison.Ordinal) && IsFileName(url[prefix.Length..]);
  }

  private static bool IsFileName(string name)
  {
    return name.Length == 68 && (name.EndsWith(".jpg", StringComparison.Ordinal) || name.EndsWith(".png", StringComparison.Ordinal))
      && name.AsSpan(0, 64).IndexOfAnyExcept("0123456789abcdef") < 0;
  }

  public Stream? Open(Guid venueId, string fileName)
  {
    if (!IsFileName(fileName))
    {
      return null;
    }

    var path = Path.Combine(root, venueId.ToString("N"), fileName);
    return File.Exists(path) ? File.OpenRead(path) : null;
  }

  public async Task WriteAsync(Guid venueId, string fileName, byte[] content, CancellationToken ct)
  {
    if (!IsFileName(fileName))
    {
      throw new ArgumentException("Invalid artist image name.", nameof(fileName));
    }

    var directory = Directory.CreateDirectory(Path.Combine(root, venueId.ToString("N")));
    var path = Path.Combine(directory.FullName, fileName);
    if (File.Exists(path))
    {
      return;
    }

    var temp = Path.Combine(directory.FullName, $"{Guid.NewGuid():N}.tmp");
    try
    {
      await File.WriteAllBytesAsync(temp, content, ct);
      File.Move(temp, path);
    }
    catch (IOException) when (File.Exists(path))
    {
      // Another writer has already published the identical content.
    }
    finally
    {
      File.Delete(temp);
    }
  }
}
