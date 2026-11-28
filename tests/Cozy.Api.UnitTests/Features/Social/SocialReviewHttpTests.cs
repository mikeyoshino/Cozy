namespace Cozy.Api.UnitTests.Features.Social;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cozy.Api.Features.Identity;
using Cozy.Application.Abstractions;
using Cozy.Contracts.Features.Chat;
using Cozy.Contracts.Features.Chat.Safety;
using Cozy.Domain.Features.Chat;
using Cozy.Domain.Features.Feed;
using Cozy.Domain.Features.Media;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static ChatTestFixture;

public sealed class SocialReviewHttpTests
{
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task Revisioned_device_removal_fences_delayed_registration_even_before_first_registration(bool registered)
  {
    await using var f = await ChatTestFixture.CreateAsync();
    using var host = Host(f);
    using var client = host.CreateClient();
    await Login(host, client, f, f.B.Id);
    var installation = Guid.NewGuid();
    var secret = new string('s', 48);
    if (registered)
      Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("api/v1/push/devices",
        new { installationId = installation, installationSecret = secret, revision = 5, platform = "android", token = "device-token", permissionGranted = true }, Ct)).StatusCode);
    using var removal = new HttpRequestMessage(HttpMethod.Delete, $"api/v1/push/devices/{installation}")
      { Content = JsonContent.Create(new { installationSecret = secret, revision = 7 }) };
    using var removed = await client.SendAsync(removal, Ct);
    Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
    using var delayed = await client.PutAsJsonAsync("api/v1/push/devices",
      new { installationId = installation, installationSecret = secret, revision = 6, platform = "android", token = "device-token", permissionGranted = true }, Ct);
    Assert.Equal(HttpStatusCode.Conflict, delayed.StatusCode);
    await using var db = f.Database.Open();
    var tombstone = await db.Set<SocialPushDevice>().SingleAsync(x => x.InstallationId == installation, Ct);
    Assert.Equal(7, tombstone.Revision);
    Assert.False(tombstone.PermissionGranted);
    using var intentional = await client.PutAsJsonAsync("api/v1/push/devices",
      new { installationId = installation, installationSecret = secret, revision = 8, platform = "android", token = "device-token", permissionGranted = true }, Ct);
    Assert.Equal(HttpStatusCode.OK, intentional.StatusCode);
  }

  [Fact]
  public async Task Device_removal_requires_matching_secret_current_owner_and_newer_revision()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    using var host = Host(f);
    using var client = host.CreateClient();
    await Login(host, client, f, f.B.Id);
    var installation = Guid.NewGuid();
    var secret = new string('s', 48);
    using var registered = await client.PutAsJsonAsync("api/v1/push/devices",
      new { installationId = installation, installationSecret = secret, revision = 5, platform = "android", token = "device-token", permissionGranted = true }, Ct);
    Assert.Equal(HttpStatusCode.OK, registered.StatusCode);
    async Task<HttpStatusCode> Remove(string proof, int revision)
    {
      using var request = new HttpRequestMessage(HttpMethod.Delete, $"api/v1/push/devices/{installation}")
        { Content = JsonContent.Create(new { installationSecret = proof, revision }) };
      using var response = await client.SendAsync(request, Ct);
      return response.StatusCode;
    }
    Assert.Equal(HttpStatusCode.Conflict, await Remove(new string('x', 48), 6));
    Assert.Equal(HttpStatusCode.Conflict, await Remove(secret, 4));
    await Login(host, client, f, f.Stranger.Id);
    Assert.Equal(HttpStatusCode.Conflict, await Remove(secret, 6));
    await using var db = f.Database.Open();
    Assert.True((await db.Set<SocialPushDevice>().SingleAsync(Ct)).PermissionGranted);
  }

  [Fact]
  public async Task Owner_can_retry_only_current_version_of_public_profile_photo_not_feed_or_private_media()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    await using var db = f.Database.Open();
    var publicPhoto = Failed(f.A.Id.Value, MediaPurpose.PublicProfile, null, f);
    var feed = Failed(f.A.Id.Value, MediaPurpose.Feed, null, f);
    var privatePhoto = Failed(f.A.Id.Value, MediaPurpose.PrivateChat, room.Id, f);
    db.AddRange(publicPhoto, feed, privatePhoto);
    await db.SaveChangesAsync(Ct);
    using var host = Host(f);
    using var client = host.CreateClient();
    await Login(host, client, f, f.B.Id);
    using var foreign = await client.PostAsJsonAsync($"api/v1/profiles/me/photos/{publicPhoto.Id}/retry",
      new { expectedVersion = publicPhoto.Version }, Ct);
    Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
    await Login(host, client, f, f.A.Id);
    foreach (var media in new[] { feed, privatePhoto })
    {
      using var wrongPurpose = await client.PostAsJsonAsync($"api/v1/profiles/me/photos/{media.Id}/retry",
        new { expectedVersion = media.Version }, Ct);
      Assert.Equal(HttpStatusCode.NotFound, wrongPurpose.StatusCode);
    }
    using var stale = await client.PostAsJsonAsync($"api/v1/profiles/me/photos/{publicPhoto.Id}/retry",
      new { expectedVersion = publicPhoto.Version - 1 }, Ct);
    Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
    using var retried = await client.PostAsJsonAsync($"api/v1/profiles/me/photos/{publicPhoto.Id}/retry",
      new { expectedVersion = publicPhoto.Version }, Ct);
    Assert.Equal(HttpStatusCode.NoContent, retried.StatusCode);
    db.ChangeTracker.Clear();
    Assert.Equal(MediaStatus.Uploaded, (await db.Set<MediaAsset>().SingleAsync(x => x.Id == publicPhoto.Id, Ct)).Status);
    Assert.Equal(1, await db.Set<MediaOutboxMessage>().CountAsync(x => x.MediaId == publicPhoto.Id, Ct));
  }

  [Fact]
  public async Task Claimed_report_evidence_is_target_scoped_audited_and_does_not_bypass_ordinary_private_routes()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    Success(await f.Send(f.A, room.Id, Guid.NewGuid()));
    Success(await f.Send(f.B, room.Id, Guid.NewGuid()));
    await using var db = f.Database.Open();
    var image = MediaAsset.Create(f.A.Id.Value, "image/png", 4, f.Database.Clock.Now, MediaPurpose.PrivateChat, room.Id);
    image.Complete(4, new string('a', 64), f.Database.Clock.Now);
    image.Finish(image.Claim(f.Database.Clock.Now)!.Value, null);
    var attachment = ChatAttachment.Create(room.Id, f.A.Id, image.Id);
    attachment.MarkReady();
    db.AddRange(image, attachment);
    await db.SaveChangesAsync(Ct);
    var target = Success(await f.Send(f.A, room.Id, Guid.NewGuid(), "reported-only-evidence", attachment.Id));
    Success(await f.Send(f.A, room.Id, Guid.NewGuid(), "unreported-private-neighbor"));
    db.Add(new MediaVariant { MediaId = image.Id, Type = "medium", Key = "report-target", Bytes = 4 });
    await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE users SET role = 2 WHERE id = {f.Stranger.Id.Value}", Ct);
    await db.SaveChangesAsync(Ct);
    using var provider = f.Provider(f.B);
    using var scope = provider.CreateScope();
    var report = Success(await Dispatch<ModerationReportDto>(scope.ServiceProvider,
      new ReportUserCommand(f.A.Id.Value, room.Id, target.Id, "harassment", "Please review")));
    using var host = Host(f, new MemoryFiles());
    using var client = host.CreateClient();
    await Login(host, client, f, f.B.Id);
    using var denied = await client.GetAsync($"api/v1/moderation/social/reports/{report.Id}/evidence", Ct);
    Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    await Login(host, client, f, f.Stranger.Id);
    using var claim = await client.PostAsJsonAsync($"api/v1/moderation/social/reports/{report.Id}/claim",
      new { expectedVersion = 0, reason = "Evidence review" }, Ct);
    Assert.Equal(HttpStatusCode.OK, claim.StatusCode);
    using var evidence = await client.GetAsync($"api/v1/moderation/social/reports/{report.Id}/evidence", Ct);
    Assert.Equal(HttpStatusCode.OK, evidence.StatusCode);
    var body = await evidence.Content.ReadAsStringAsync(Ct);
    Assert.Contains("reported-only-evidence", body);
    Assert.DoesNotContain("unreported-private-neighbor", body);
    using var stream = await client.GetAsync($"api/v1/moderation/social/reports/{report.Id}/evidence/image?variant=medium", Ct);
    Assert.Equal(HttpStatusCode.OK, stream.StatusCode);
    Assert.Equal(new byte[] { 1, 2, 3, 4 }, await stream.Content.ReadAsByteArrayAsync(Ct));
    Assert.Contains("no-store", stream.Headers.CacheControl!.ToString());
    using var missing = await client.GetAsync($"api/v1/moderation/social/reports/{Guid.NewGuid()}/evidence", Ct);
    Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    using var ordinary = await client.GetAsync($"api/v1/chat/conversations/{room.Id}/attachments/{attachment.Id}/content", Ct);
    Assert.NotEqual(HttpStatusCode.OK, ordinary.StatusCode);
    var audit = await db.Set<ModerationAudit>().AsNoTracking().Where(x => x.TargetId == report.Id && x.Permission == "SocialEvidence").ToArrayAsync(Ct);
    Assert.Equal(2, audit.Length);
    Assert.All(audit, x => Assert.DoesNotContain("reported-only-evidence", x.Reason));
  }

  private static MediaAsset Failed(Guid owner, MediaPurpose purpose, Guid? room, ChatTestFixture f)
  {
    var asset = MediaAsset.Create(owner, "image/png", 4, f.Database.Clock.Now, purpose, room);
    asset.Complete(4, new string('a', 64), f.Database.Clock.Now);
    asset.Finish(asset.Claim(f.Database.Clock.Now)!.Value, "media_processing_unavailable");
    return asset;
  }

  private static WebApplicationFactory<IdentityController> Host(ChatTestFixture f, IFileStorage? files = null) =>
    new WebApplicationFactory<IdentityController>().WithWebHostBuilder(builder =>
    {
      builder.UseEnvironment("Production");
      builder.UseSetting("ConnectionStrings:Cozy", f.Database.ConnectionString);
      builder.UseSetting("Jwt:Key", "cozy-final-review-test-key-at-least-thirty-two-bytes-long");
      builder.UseSetting("Jwt:Issuer", "cozy-final-review");
      builder.UseSetting("Jwt:Audience", "cozy");
      builder.ConfigureServices(services =>
      {
        services.AddSingleton<TimeProvider>(f.Database.Clock);
        if (files is not null) services.AddSingleton(files);
      });
    });

  private static async Task Login(WebApplicationFactory<IdentityController> host, HttpClient client, ChatTestFixture f,
    Cozy.Domain.Features.Identity.UserId user)
  {
    await using var db = f.Database.Open();
    var actor = await db.Users.AsNoTracking().SingleAsync(x => x.Id == user, Ct);
    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
      host.Services.GetRequiredService<ITokenService>().CreateAccessToken(actor));
  }

  private sealed class MemoryFiles : IFileStorage
  {
    public Task<Stream?> OpenReadAsync(string key, CancellationToken ct) =>
      Task.FromResult<Stream?>(key == "report-target" ? new MemoryStream([1, 2, 3, 4]) : null);
    public Task SaveAsync(string key, Stream content, long maximumBytes, CancellationToken ct) => throw new NotSupportedException();
    public Task DeleteAsync(string key, CancellationToken ct) => Task.CompletedTask;
    public Task CleanupTemporaryAsync(DateTimeOffset olderThan, CancellationToken ct) => Task.CompletedTask;
  }
}
