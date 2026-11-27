namespace Cozy.Api.UnitTests.Features.Feed;

using System.Diagnostics;
using Cozy.Application.Abstractions;
using Cozy.Application.Common.Diagnostics;
using Cozy.Application.Features.Media;
using Cozy.Domain.Features.Media;
using Cozy.Workers.Media;
using SkiaSharp;
using Xunit;

public sealed class ImageProcessorTests
{
  [Theory]
  [InlineData(1800, 1200, 320, 213, 720, 480, 1080, 720)]
  [InlineData(100, 80, 100, 80, 100, 80, 100, 80)]
  public async Task Converts_to_three_webp_sizes_without_upscaling(int width, int height,
    int tw, int th, int mw, int mh, int lw, int lh)
  {
    var files = new MemoryFiles();
    using var bitmap = new SKBitmap(width, height);
    bitmap.Erase(SKColors.Red);
    using var image = SKImage.FromBitmap(bitmap);
    using var png = image.Encode(SKEncodedImageFormat.Png, 100);
    var asset = MediaAsset.Create(Guid.NewGuid(), "image/png", png.Size, DateTimeOffset.UtcNow);
    files.Data[MediaStorageKeys.Staging(asset.Id)] = png.ToArray();
    var variants = await new ImageProcessor(files).ProcessAsync(asset, TestContext.Current.CancellationToken);
    Assert.Equal([(tw, th), (mw, mh), (lw, lh)], variants.Select(x => (x.Width, x.Height)));
    foreach (var variant in variants)
    {
      using var codec = SKCodec.Create(new MemoryStream(files.Data[variant.Key]));
      Assert.Equal(SKEncodedImageFormat.Webp, codec.EncodedFormat);
      Assert.Equal(variant.Width, codec.Info.Width);
      Assert.Equal(variant.Height, codec.Info.Height);
    }
  }

  [Fact]
  public async Task Rejects_corrupt_and_mismatched_content_before_creating_variants()
  {
    var files = new MemoryFiles();
    var asset = MediaAsset.Create(Guid.NewGuid(), "image/jpeg", 8, DateTimeOffset.UtcNow);
    files.Data[MediaStorageKeys.Staging(asset.Id)] = "notimage"u8.ToArray();
    var processor = new ImageProcessor(files);
    await Assert.ThrowsAsync<InvalidDataException>(() => processor.ProcessAsync(asset, TestContext.Current.CancellationToken));
    using var bitmap = new SKBitmap(10, 10);
    using var image = SKImage.FromBitmap(bitmap);
    using var png = image.Encode(SKEncodedImageFormat.Png, 100);
    files.Data[MediaStorageKeys.Staging(asset.Id)] = png.ToArray();
    await Assert.ThrowsAsync<InvalidDataException>(() => processor.ProcessAsync(asset, TestContext.Current.CancellationToken));
    Assert.Single(files.Data);
  }

  [Theory]
  [InlineData(false, "invalid_image", ActivityStatusCode.Error)]
  [InlineData(true, "cancelled", ActivityStatusCode.Unset)]
  public async Task TracesInvalidImageSeparatelyFromCancellation(bool cancel, string outcome, ActivityStatusCode status)
  {
    Activity? observed = null;
    using var parent = new Activity("media-test").SetIdFormat(ActivityIdFormat.W3C).Start();
    using var listener = new ActivityListener
    {
      ShouldListenTo = source => source.Name == CozyDiagnostics.SourceName,
      Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
      ActivityStopped = activity =>
      {
        if (activity.ParentSpanId == parent.SpanId && activity.OperationName == "media.image.encode")
        {
          observed = activity;
        }
      }
    };
    ActivitySource.AddActivityListener(listener);
    using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
    var files = new MemoryFiles();
    var asset = MediaAsset.Create(Guid.NewGuid(), "image/jpeg", 8, DateTimeOffset.UtcNow);
    files.Data[MediaStorageKeys.Staging(asset.Id)] = "notimage"u8.ToArray();
    var processor = new ImageProcessor(files);
    if (cancel)
    {
      cancellation.Cancel();
      await Assert.ThrowsAnyAsync<OperationCanceledException>(() => processor.ProcessAsync(asset, cancellation.Token));
    }
    else
    {
      await Assert.ThrowsAsync<InvalidDataException>(() => processor.ProcessAsync(asset, cancellation.Token));
    }

    Assert.NotNull(observed);
    Assert.Equal(status, observed.Status);
    Assert.Equal(outcome, Assert.Single(observed.TagObjects).Value);
  }

  private sealed class MemoryFiles : IFileStorage
  {
    public Dictionary<string, byte[]> Data { get; } = [];

    public async Task SaveAsync(string key, Stream content, long maximumBytes, CancellationToken ct)
    {
      using var output = new MemoryStream();
      await content.CopyToAsync(output, ct);
      Assert.True(output.Length <= maximumBytes);
      Data[key] = output.ToArray();
    }

    public Task<Stream?> OpenReadAsync(string key, CancellationToken ct)
    {
      return Task.FromResult<Stream?>(Data.TryGetValue(key, out var bytes) ? new MemoryStream(bytes) : null);
    }

    public Task DeleteAsync(string key, CancellationToken ct)
    {
      Data.Remove(key);
      return Task.CompletedTask;
    }

    public Task CleanupTemporaryAsync(DateTimeOffset olderThan, CancellationToken ct)
    {
      return Task.CompletedTask;
    }
  }
}
