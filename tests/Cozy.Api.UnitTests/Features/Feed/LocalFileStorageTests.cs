namespace Cozy.Api.UnitTests.Features.Feed;

using Cozy.Infrastructure.Features.Media;
using Microsoft.Extensions.Configuration;
using Xunit;

public sealed class LocalFileStorageTests : IDisposable
{
  private readonly string root = Path.Combine(AppContext.BaseDirectory, "media-tests", Guid.NewGuid().ToString("N"));
  private LocalFileStorage CreateStore()
  {
    return new LocalFileStorage(new ConfigurationBuilder().AddInMemoryCollection(
      new Dictionary<string, string?> { ["Media:Root"] = root }).Build());
  }

  [Theory]
  [InlineData("../private")]
  [InlineData("/outside")]
  [InlineData("staging/../../private")]
  [InlineData("staging\\private")]
  public async Task Rejects_keys_that_escape_the_media_root(string key)
  {
    var store = CreateStore();
    await Assert.ThrowsAsync<ArgumentException>(async () => await store.OpenReadAsync(key, TestContext.Current.CancellationToken));
  }

  [Fact]
  public async Task Oversized_replacement_keeps_original_and_cleans_partial_file()
  {
    var store = CreateStore();
    using var original = new MemoryStream([1, 2, 3]);
    await store.SaveAsync("staging/source", original, 3, TestContext.Current.CancellationToken);
    using var replacement = new MemoryStream([4, 5, 6, 7]);
    await Assert.ThrowsAsync<IOException>(() => store.SaveAsync("staging/source", replacement, 3, TestContext.Current.CancellationToken));
    await using var saved = await store.OpenReadAsync("staging/source", TestContext.Current.CancellationToken);
    Assert.NotNull(saved);
    using var actual = new MemoryStream();
    await saved.CopyToAsync(actual, TestContext.Current.CancellationToken);
    Assert.Equal(new byte[] { 1, 2, 3 }, actual.ToArray());
    Assert.Single(Directory.GetFiles(root, "*", SearchOption.AllDirectories));
  }

  [Fact]
  public async Task Crash_cleanup_removes_only_old_temporary_files()
  {
    var store = CreateStore();
    var old = Path.Combine(root, "source.old.tmp");
    var active = Path.Combine(root, "source.active.tmp");
    var published = Path.Combine(root, "large.webp");
    File.WriteAllText(old, "partial");
    File.WriteAllText(active, "in progress");
    File.WriteAllText(published, "ready");
    File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-2));
    await store.CleanupTemporaryAsync(DateTimeOffset.UtcNow.AddDays(-1), TestContext.Current.CancellationToken);
    Assert.False(File.Exists(old));
    Assert.True(File.Exists(active));
    Assert.True(File.Exists(published));
  }

  [Fact]
  public async Task Missing_and_repeated_deletion_are_safe()
  {
    var store = CreateStore();
    Assert.Null(await store.OpenReadAsync("missing", TestContext.Current.CancellationToken));
    await store.DeleteAsync("missing", TestContext.Current.CancellationToken);
    await store.DeleteAsync("missing", TestContext.Current.CancellationToken);
  }

  public void Dispose()
  {
    if (Directory.Exists(root))
    {
      Directory.Delete(root, recursive: true);
    }
  }
}
