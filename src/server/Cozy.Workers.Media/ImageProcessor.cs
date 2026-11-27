namespace Cozy.Workers.Media;

using Cozy.Application.Abstractions;
using Cozy.Application.Common.Diagnostics;
using Cozy.Application.Features.Media;
using Cozy.Domain.Features.Media;
using SkiaSharp;

public sealed class ImageProcessor(IFileStorage files)
{
  public async Task<IReadOnlyList<MediaVariant>> ProcessAsync(MediaAsset asset, CancellationToken ct)
  {
    using var activity = CozyDiagnostics.StartOperation("media.image.encode");
    try
    {
      ct.ThrowIfCancellationRequested();
      var variants = await EncodeAsync(asset, ct);
      CozyDiagnostics.SetOutcome(activity, CozyDiagnostics.Success);
      return variants;
    }
    catch (Exception exception)
    {
      CozyDiagnostics.SetOutcome(activity, exception is InvalidDataException
        ? CozyDiagnostics.InvalidImage : CozyDiagnostics.ExceptionOutcome(exception, ct));
      throw;
    }
  }

  private async Task<IReadOnlyList<MediaVariant>> EncodeAsync(MediaAsset asset, CancellationToken ct)
  {
    await using var input = await files.OpenReadAsync(MediaStorageKeys.Staging(asset.Id), ct)
      ?? throw new IOException("Staging image unavailable.");
    using var codec = SKCodec.Create(input);
    if (codec is null || codec.Info.Width <= 0 || codec.Info.Height <= 0 ||
        (long)codec.Info.Width * codec.Info.Height > 24_000_000 || codec.Info.Height > 12000 || codec.Info.Width > 12000 ||
        codec.FrameCount > 1 || codec.EncodedFormat is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png or SKEncodedImageFormat.Webp))
    {
      throw new InvalidDataException("Invalid image dimensions or format.");
    }
    var expectedType = codec.EncodedFormat switch
    {
      SKEncodedImageFormat.Jpeg => "image/jpeg",
      SKEncodedImageFormat.Png => "image/png",
      _ => "image/webp"
    };
    if (asset.ContentType != expectedType)
    {
      throw new InvalidDataException("Image signature does not match its declared type.");
    }
    using var source = SKBitmap.Decode(codec) ?? throw new InvalidDataException("Image cannot be decoded.");
    var swap = codec.EncodedOrigin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
    using var oriented = new SKBitmap(swap ? source.Height : source.Width, swap ? source.Width : source.Height);
    using (var canvas = new SKCanvas(oriented))
    {
      switch (codec.EncodedOrigin)
      {
        case SKEncodedOrigin.TopRight: canvas.Translate(source.Width, 0); canvas.Scale(-1, 1); break;
        case SKEncodedOrigin.BottomRight: canvas.Translate(source.Width, source.Height); canvas.RotateDegrees(180); break;
        case SKEncodedOrigin.BottomLeft: canvas.Translate(0, source.Height); canvas.Scale(1, -1); break;
        case SKEncodedOrigin.LeftTop: canvas.RotateDegrees(90); canvas.Scale(1, -1); break;
        case SKEncodedOrigin.RightTop: canvas.Translate(source.Height, 0); canvas.RotateDegrees(90); break;
        case SKEncodedOrigin.RightBottom: canvas.Translate(source.Height, source.Width); canvas.RotateDegrees(90); canvas.Scale(-1, 1); break;
        case SKEncodedOrigin.LeftBottom: canvas.Translate(0, source.Width); canvas.RotateDegrees(-90); break;
      }
      canvas.DrawBitmap(source, 0, 0);
    }
    var variants = new List<MediaVariant>();
    foreach (var (name, maximum) in new[] { ("thumbnail", 320), ("medium", 720), ("large", 1080) })
    {
      ct.ThrowIfCancellationRequested();
      var scale = Math.Min(1d, (double)maximum / Math.Max(oriented.Width, oriented.Height));
      var width = Math.Max(1, (int)Math.Round(oriented.Width * scale));
      var height = Math.Max(1, (int)Math.Round(oriented.Height * scale));
      using var resized = oriented.Resize(new SKImageInfo(width, height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear))
        ?? throw new InvalidDataException("Image cannot be resized.");
      using var image = SKImage.FromBitmap(resized);
      using var encoded = image.Encode(SKEncodedImageFormat.Webp, 85) ?? throw new InvalidDataException("Image cannot be encoded.");
      using var output = encoded.AsStream();
      var key = MediaStorageKeys.Variant(asset.Id, name, 1);
      await files.SaveAsync(key, output, MediaAsset.MaximumBytes, ct);
      variants.Add(new() { MediaId = asset.Id, Type = name, Key = key, Width = width, Height = height, Bytes = encoded.Size });
    }
    return variants;
  }
}
