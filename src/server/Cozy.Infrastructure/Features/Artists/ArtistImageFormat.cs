namespace Cozy.Infrastructure.Features.Artists;

using System.Buffers.Binary;

internal static class ArtistImageFormat
{
  public static string? Extension(ReadOnlySpan<byte> bytes)
  {
    ReadOnlySpan<byte> pngSignature = [137, 80, 78, 71, 13, 10, 26, 10];
    if (bytes.StartsWith(pngSignature) && IsPng(bytes[pngSignature.Length..]))
    {
      return "png";
    }

    ReadOnlySpan<byte> jpegStart = [0xff, 0xd8];
    ReadOnlySpan<byte> jpegEnd = [0xff, 0xd9];
    if (bytes.Length > 4 && bytes.StartsWith(jpegStart) && bytes.EndsWith(jpegEnd) && IsJpeg(bytes[2..^2]))
    {
      return "jpg";
    }

    return null;
  }

  private static bool IsPng(ReadOnlySpan<byte> chunks)
  {
    // The PNG header contains nonzero dimensions, followed by data chunks and an empty end chunk.
    if (chunks.Length < 25 || BinaryPrimitives.ReadUInt32BigEndian(chunks) != 13 || !chunks.Slice(4, 4).SequenceEqual("IHDR"u8)
      || BinaryPrimitives.ReadInt32BigEndian(chunks[8..]) <= 0 || BinaryPrimitives.ReadInt32BigEndian(chunks[12..]) <= 0
      || chunks[18] != 0 || chunks[19] != 0 || chunks[20] > 1)
    {
      return false;
    }

    chunks = chunks[25..];
    var hasData = false;
    while (chunks.Length >= 12)
    {
      var length = BinaryPrimitives.ReadUInt32BigEndian(chunks);
      if (length > chunks.Length - 12)
      {
        return false;
      }

      var type = chunks.Slice(4, 4);
      if (type.SequenceEqual("IEND"u8))
      {
        return hasData && length == 0 && chunks.Length == 12 && chunks[8..].SequenceEqual(new byte[] { 0xae, 0x42, 0x60, 0x82 });
      }

      hasData |= length > 0 && type.SequenceEqual("IDAT"u8);
      chunks = chunks[(12 + (int)length)..];
    }

    return false;
  }

  private static bool IsJpeg(ReadOnlySpan<byte> segments)
  {
    // Walk the length-delimited marker segments through the first frame and entropy-coded scan.
    var hasFrame = false;
    while (segments.Length > 3 && segments[0] == 0xff)
    {
      segments = segments[1..];
      if (segments[0] == 0xff)
      {
        continue;
      }

      var marker = segments[0];
      var size = BinaryPrimitives.ReadUInt16BigEndian(segments[1..]);
      if (size < 2 || size >= segments.Length)
      {
        return false;
      }

      if (marker is >= 0xc0 and <= 0xcf and not (0xc4 or 0xc8 or 0xcc))
      {
        if (size < 11 || size != 8 + 3 * segments[8] || BinaryPrimitives.ReadUInt16BigEndian(segments[4..]) == 0
          || BinaryPrimitives.ReadUInt16BigEndian(segments[6..]) == 0)
        {
          return false;
        }
        hasFrame = true;
      }
      else if (marker == 0xda)
      {
        return hasFrame && size >= 8 && size == 6 + 2 * segments[3] && segments.Length > size + 1;
      }

      segments = segments[(size + 1)..];
    }

    return false;
  }
}
