namespace Cozy.Api.UnitTests.Features.Social;

using Cozy.Application.Features.Chat;
using Cozy.Domain.Features.Chat;
using Cozy.Domain.Features.Media;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static ChatTestFixture;

public sealed class PrivateImagesTests
{
  [Fact]
  public async Task Ready_feed_media_cannot_be_reused_as_a_private_chat_attachment()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    await using var db = f.Database.Open();
    var media = MediaAsset.Create(f.A.Id.Value, "image/png", 100, f.Database.Clock.Now);
    media.Complete(100, new string('a', 64), f.Database.Clock.Now);
    media.Finish(media.Claim(f.Database.Clock.Now)!.Value, null);
    var attachment = ChatAttachment.Create(room.Id, f.A.Id, media.Id);
    attachment.MarkReady();
    db.AddRange(media, attachment);
    await db.SaveChangesAsync(Ct);
    using var provider = f.Provider(f.A);
    using var scope = provider.CreateScope();
    Assert.Null(await scope.ServiceProvider.GetRequiredService<IAttachmentAccess>().ReadyOwnedAsync(attachment.Id, room.Id, f.A.Id, Ct));
  }

  [Fact]
  public void Media_purpose_supports_separate_private_limit_without_increasing_feed_limit()
  {
    var purpose = typeof(MediaAsset).Assembly.GetType("Cozy.Domain.Features.Media.MediaPurpose");
    Assert.NotNull(purpose);
    Assert.Equal(["Feed", "PublicProfile", "PrivateChat"], Enum.GetNames(purpose));
    Assert.Equal(6 * 1024 * 1024, MediaAsset.MaximumBytes);
    Assert.NotNull(typeof(MediaAsset).GetProperty("Purpose"));
    Assert.NotNull(typeof(MediaAsset).GetProperty("PrivateConversationId"));
    Assert.NotNull(typeof(MediaAsset).GetProperty("ChatMessageId"));
  }
}
