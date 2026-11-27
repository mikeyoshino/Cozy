namespace Cozy.Mobile.Shared.Media;

public static class FeedPhotoPicker
{
  public static async Task<IReadOnlyList<string>> PickAsync(string directory, int slots, CancellationToken ct)
  {
    if (slots <= 0) return [];
    var files = await FilePicker.Default.PickMultipleAsync(new PickOptions { FileTypes = FilePickerFileType.Images });
    var paths = new List<string>();
    Directory.CreateDirectory(directory);
    foreach (var file in (files ?? []).Take(slots))
    {
      if (file is null) throw new InvalidDataException("UnsupportedImage");
      using var source = await file.OpenReadAsync();
      using var input = new MemoryStream();
      var buffer = new byte[65536];
      int read;
      while ((read = await source.ReadAsync(buffer, ct)) > 0)
      {
        if (input.Length + read > 6 * 1024 * 1024) throw new InvalidDataException("ImageTooLarge");
        input.Write(buffer, 0, read);
      }
      var jpeg = await Task.Run(() => Compress(input.ToArray(), 1600, 86), ct);
      var path = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".jpg");
      await File.WriteAllBytesAsync(path, jpeg, ct);
      paths.Add(path);
    }
    return paths;
  }

  private static byte[] Compress(byte[] bytes, int maximum, int quality)
  {
#if ANDROID
    using var bounds = new Android.Graphics.BitmapFactory.Options { InJustDecodeBounds = true };
    Android.Graphics.BitmapFactory.DecodeByteArray(bytes, 0, bytes.Length, bounds);
    if (bounds.OutWidth <= 0 || bounds.OutHeight <= 0 || (long)bounds.OutWidth * bounds.OutHeight > 80000000) throw new InvalidDataException("UnsupportedImage");
    var sample = 1;
    while (Math.Max(bounds.OutWidth, bounds.OutHeight) / sample > maximum * 2) sample *= 2;
    using var options = new Android.Graphics.BitmapFactory.Options { InSampleSize = sample };
    using var bitmap = Android.Graphics.BitmapFactory.DecodeByteArray(bytes, 0, bytes.Length, options) ?? throw new InvalidDataException("UnsupportedImage");
    var scale = Math.Min(1d, (double)maximum / Math.Max(bitmap.Width, bitmap.Height));
    using var resized = Android.Graphics.Bitmap.CreateScaledBitmap(bitmap, Math.Max(1, (int)(bitmap.Width * scale)), Math.Max(1, (int)(bitmap.Height * scale)), true);
    using var exifStream = new MemoryStream(bytes);
    using var exif = new AndroidX.ExifInterface.Media.ExifInterface(exifStream);
    var orientation = exif.GetAttributeInt(AndroidX.ExifInterface.Media.ExifInterface.TagOrientation, 1);
    using var matrix = new Android.Graphics.Matrix();
    switch (orientation)
    {
      case 2: matrix.SetScale(-1, 1); break;
      case 3: matrix.SetRotate(180); break;
      case 4: matrix.SetScale(1, -1); break;
      case 5: matrix.SetRotate(90); matrix.PostScale(-1, 1); break;
      case 6: matrix.SetRotate(90); break;
      case 7: matrix.SetRotate(270); matrix.PostScale(-1, 1); break;
      case 8: matrix.SetRotate(270); break;
    }
    using var oriented = Android.Graphics.Bitmap.CreateBitmap(resized, 0, 0, resized.Width, resized.Height, matrix, true)!;
    using var output = new MemoryStream();
    oriented.Compress(Android.Graphics.Bitmap.CompressFormat.Jpeg!, quality, output);
    return output.ToArray();
#else
    using var input = new MemoryStream(bytes);
    using var image = Microsoft.Maui.Graphics.Platform.PlatformImage.FromStream(input);
    using var resized = image.Downsize(maximum, maximum, true);
    using var output = new MemoryStream();
    resized.Save(output, Microsoft.Maui.Graphics.ImageFormat.Jpeg, quality / 100f);
    return output.ToArray();
#endif
  }

}
