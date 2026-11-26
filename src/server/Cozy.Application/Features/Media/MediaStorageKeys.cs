namespace Cozy.Application.Features.Media;

public static class MediaStorageKeys
{
  public static string Staging(Guid id)
  {
    return $"staging/{id:N}/source";
  }

  public static string Variant(Guid id, string variant, int version)
  {
    if (variant is not ("thumbnail" or "medium" or "large") || version <= 0)
    {
      throw new ArgumentException("Invalid media variant.");
    }
    return $"processed/{id:N}/{version}/{variant}.webp";
  }
}
