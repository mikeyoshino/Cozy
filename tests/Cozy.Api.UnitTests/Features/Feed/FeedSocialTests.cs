namespace Cozy.Api.UnitTests.Features.Feed;

using Cozy.Api.Features.Feed;
using Cozy.Application.Abstractions;
using Cozy.Application.Features.Feed;
using Cozy.Contracts.Features.Feed.V2;
using Cozy.Domain.Features.Feed;
using Cozy.Domain.Features.Identity;
using Cozy.Domain.Features.Media;
using Cozy.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

public sealed class FeedSocialTests(ITestOutputHelper output) : IAsyncLifetime
{
  private sealed record Current(Guid UserId) : ICurrentUser
  {
    public string Role => "User";
    public bool IsAuthenticated => true;
  }

  private DbContextOptions<CozyDbContext> options = null!;
  private readonly IFeedCursorProtector cursor = new FeedCursorProtector(new EphemeralDataProtectionProvider());
  private Guid author, reader, admin;
  private CancellationToken Ct => TestContext.Current.CancellationToken;

  public async ValueTask InitializeAsync()
  {
    var connection = Environment.GetEnvironmentVariable("COZY_TEST_POSTGRES");
    Assert.SkipWhen(string.IsNullOrWhiteSpace(connection), "Set COZY_TEST_POSTGRES for real feed transaction tests.");
    var source = new NpgsqlConnectionStringBuilder(connection) { Database = $"feed_test_{Guid.NewGuid():N}", Pooling = true };
    options = new DbContextOptionsBuilder<CozyDbContext>().UseNpgsql(source.ConnectionString).Options;
    await using var db = new CozyDbContext(options);
    await db.Database.MigrateAsync(Ct);
    var a = User.Register("0811111111", "Author");
    var b = User.Register("0822222222", "Reader");
    var c = User.Register("0833333333", "Admin", UserRole.Admin);
    author = a.Id.Value;
    reader = b.Id.Value;
    admin = c.Id.Value;
    db.AddRange(a, b, c);
    await db.SaveChangesAsync(Ct);
  }

  public async ValueTask DisposeAsync()
  {
    if (options is not null)
    {
      await using var db = new CozyDbContext(options);
      await db.Database.EnsureDeletedAsync(CancellationToken.None);
    }
  }

  private async Task<T> Run<T>(Guid actor, Func<FeedService, Task<T>> operation)
  {
    await using var db = new CozyDbContext(options);
    return await operation(new FeedService(db, new Current(actor), new PostgresFeedTransactionLocks(db), cursor, new Cozy.Infrastructure.Features.Feed.FeedPostPaging()));
  }

  private Task<PostState> Create(string text = "Hello", string? key = null) =>
    Run(author, s => s.Create(new(text, null, [], []), key ?? Guid.NewGuid().ToString(), Ct));

  [Fact]
  public async Task Cursor_is_query_bound_and_stable_and_personal_filters_apply()
  {
    var first = await Create("first");
    var second = await Create("second");
    var page = await Run(reader, s => s.Feed(new(Limit: 1), Ct));
    Assert.Single(page.Items);
    Assert.True(page.HasMore);
    await Create("newer");
    var next = await Run(reader, s => s.Feed(new(Cursor: page.NextCursor, Limit: 1), Ct));
    Assert.DoesNotContain(next.Items, x => x.Id == page.Items[0].Id);
    await Assert.ThrowsAsync<FeedException>(() => Run(reader, s => s.Feed(new(Cursor: page.NextCursor, Limit: 1, Q: "changed"), Ct)));
    await Run(reader, s => s.Personal(first.PostId, "hide", true, Ct));
    await Run(reader, s => s.Personal(first.PostId, "hide", true, Ct));
    await Run(reader, s => s.Relationship(author, "mute", true, Ct));
    Assert.Empty((await Run(reader, s => s.Feed(new(), Ct))).Items);
    Assert.Equal(3, (await Run(author, s => s.Feed(new(), Ct))).Items.Count);
    await Assert.ThrowsAsync<FeedException>(() => Run(reader, s => s.Get(second.PostId, Ct)));
  }

  [Fact]
  public async Task Parallel_reactions_follow_and_save_are_desired_state_and_notifications_deduplicate()
  {
    var post = await Create();
    await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Run(reader, s => s.React(post.PostId, true, false, Ct))));
    Assert.Equal(1, (await Run(author, s => s.Get(post.PostId, Ct))).LikeCount);
    Assert.Single((await Run(author, s => s.Notifications(null, 20, Ct))).Items);
    await Run(reader, s => s.React(post.PostId, false, false, Ct));
    await Run(reader, s => s.React(post.PostId, true, false, Ct));
    Assert.Single((await Run(author, s => s.Notifications(null, 20, Ct))).Items);
    await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Run(reader, s => s.Relationship(author, "follow", true, Ct))));
    Assert.Equal(1, (await Run(reader, s => s.Profile(author, Ct))).FollowerCount);
    await Run(reader, s => s.Personal(post.PostId, "save", true, Ct));
    Assert.Single((await Run(reader, s => s.Feed(new(), Ct, saved: true))).Items);
    await Assert.ThrowsAsync<FeedException>(() => Run(reader, s => s.Relationship(reader, "follow", true, Ct)));
  }

  [Fact]
  public async Task Comment_retry_mentions_reply_roots_and_notification_access_are_checked()
  {
    var post = await Create();
    var other = await Create("other");
    var handle = "@u" + author.ToString("N");
    var input = new CreateFeedComment(handle, null, [new(author, 0, handle.Length)]);
    var comment = await Run(reader, s => s.AddComment(post.PostId, input, "comment-key", Ct));
    Assert.Equal(comment.Id, (await Run(reader, s => s.AddComment(post.PostId, input, "comment-key", Ct))).Id);
    await Assert.ThrowsAsync<FeedException>(() => Run(reader, s => s.AddComment(other.PostId, new("wrong root", comment.Id, []), "cross", Ct)));
    var reply = await Run(author, s => s.AddComment(post.PostId, new("reply", comment.Id, []), "reply", Ct));
    await Assert.ThrowsAsync<FeedException>(() => Run(reader, s => s.AddComment(post.PostId, new("deep", reply.Id, []), "deep", Ct)));
    var notices = await Run(author, s => s.Notifications(null, 20, Ct));
    Assert.Equal(2, notices.UnreadCount);
    await Assert.ThrowsAsync<FeedException>(() => Run(reader, s => s.Read(notices.Items[0].Id, Ct)));
    await Run(author, s => s.ReadAll(new(notices.Cutoff), Ct));
    Assert.Equal(0, (await Run(author, s => s.Notifications(null, 20, Ct))).UnreadCount);
  }

  [Fact]
  public async Task Reports_hide_atomically_and_only_database_admin_can_moderate_with_versions_and_audit()
  {
    var post = await Create();
    var report = await Run(reader, s => s.Report(post.PostId, new("spam"), "report", Ct));
    Assert.Equal(report.Id, (await Run(reader, s => s.Report(post.PostId, new("spam"), "again", Ct))).Id);
    Assert.Empty((await Run(reader, s => s.Feed(new(), Ct))).Items);
    var denied = await Assert.ThrowsAsync<FeedException>(() => Run(author, s => s.Moderate(post.PostId, new("review", post.Version), false, Ct)));
    Assert.Equal(403, denied.Error.Status);
    var removed = await Run(admin, s => s.Moderate(post.PostId, new("spam confirmed", post.Version), false, Ct));
    Assert.Equal("Removed", removed.Status);
    await Assert.ThrowsAsync<FeedException>(() => Run(admin, s => s.Moderate(post.PostId, new("restore", post.Version), true, Ct)));
    var restored = await Run(admin, s => s.Moderate(post.PostId, new("appeal", removed.Version), true, Ct));
    Assert.Equal("Published", restored.Status);
    Assert.Equal(2, (await Run(admin, s => s.Audits(post.PostId, Ct))).Count);
    await Run(admin, s => s.ManageReport(report.Id, new("dismiss", report.Version, "dismiss"), false, Ct));
    Assert.Equal("Resolved", (await Run(admin, s => s.ReportDetail(report.Id, Ct))).Status);
  }

  [Fact]
  public async Task Create_replays_rejects_changed_payload_foreign_media_and_deleted_posts_never_republish()
  {
    var post = await Create("once", "key");
    Assert.Equal(post.PostId, (await Create("once", "key")).PostId);
    await Assert.ThrowsAsync<FeedException>(() => Create("changed", "key"));
    Guid mediaId;
    await using (var db = new CozyDbContext(options))
    {
      var media = MediaAsset.Create(reader, "image/png", 100, DateTimeOffset.UtcNow);
      mediaId = media.Id;
      db.Add(media);
      await db.SaveChangesAsync(Ct);
    }
    await Assert.ThrowsAsync<FeedException>(() => Run(author, s => s.Create(new("photo", null, [mediaId], []), "foreign", Ct)));
    var pending = await Run(reader, s => s.Create(new("", null, [mediaId], []), "pending", Ct));
    Assert.Equal("PendingMedia", pending.Status);
    Assert.DoesNotContain((await Run(author, s => s.Feed(new(), Ct))).Items, x => x.Id == pending.PostId);
    await Run(reader, s => s.Delete(pending.PostId, pending.Version, Ct));
    await using var check = new CozyDbContext(options);
    var deleted = await check.Posts.SingleAsync(x => x.Id == new PostId(pending.PostId), Ct);
    Assert.False(deleted.ReconcileMedia(true, false, DateTimeOffset.UtcNow));
  }

  [Fact]
  public async Task Boundaries_ordered_attachments_mentions_and_legacy_visibility_are_enforced()
  {
    await Create(new string('a', 500));
    await Assert.ThrowsAsync<Cozy.Domain.Common.DomainException>(() => Create(new string('a', 501)));
    await Assert.ThrowsAsync<Cozy.Domain.Common.DomainException>(() => Create(""));
    var media = Enumerable.Range(0, 4).Select(_ => MediaAsset.Create(author, "image/png", 100, DateTimeOffset.UtcNow)).ToArray();
    await using (var db = new CozyDbContext(options))
    {
      foreach (var asset in media)
      {
        asset.Complete(100, new string('a', 64), DateTimeOffset.UtcNow);
        asset.Finish(asset.Claim(DateTimeOffset.UtcNow)!.Value, null);
      }
      db.AddRange(media);
      db.Add(Post.Publish(author, "followers only", visibility: PostVisibility.Followers));
      db.Add(Post.Publish(author, "group only", visibility: PostVisibility.Group));
      await db.SaveChangesAsync(Ct);
    }
    var ids = media.Reverse().Select(x => x.Id).ToArray();
    var photo = await Run(author, s => s.Create(new("", null, ids, []), "ordered", Ct));
    Assert.Equal("Published", photo.Status);
    Assert.Equal(ids, (await Run(reader, s => s.Get(photo.PostId, Ct))).Media.Select(x => x.Id));
    Assert.DoesNotContain((await Run(reader, s => s.Feed(new(), Ct))).Items, x => x.Text.Contains("only"));
    await Run(reader, s => s.Relationship(author, "follow", true, Ct));
    Assert.Contains((await Run(reader, s => s.Feed(new(), Ct))).Items, x => x.Text == "followers only");
    Assert.DoesNotContain((await Run(reader, s => s.Feed(new(), Ct))).Items, x => x.Text == "group only");
    await Assert.ThrowsAsync<FeedException>(() => Run(author, s => s.Create(new("x", null, [], [new(reader, int.MaxValue, 5)]), "span", Ct)));
    var handle = "@u" + reader.ToString("N");
    await Run(author, s => s.Create(new(handle + " " + handle, null, [], [new(reader, 0, handle.Length), new(reader, handle.Length + 1, handle.Length)]), "mentions", Ct));
    Assert.Single((await Run(reader, s => s.Notifications(null, 20, Ct))).Items, x => x.Kind == "mention");
    await Assert.ThrowsAsync<FeedException>(() => Run(author, s => s.AddComment(photo.PostId, new(new string('a', 281), null, []), "too-long", Ct)));
  }

  [Fact]
  public async Task All_collections_use_stable_keysets_with_modest_fixture_and_query_latency_is_measured()
  {
    var post = await Create();
    await using (var db = new CozyDbContext(options))
    {
      for (var index = 0; index < 100; index++)
      {
        var person = User.Register("089" + index.ToString("D7"), "Fixture " + index);
        db.Add(person);
        db.Add(Post.Publish(author, "fixture " + index));
        db.Add(new FeedComment { PostId = post.PostId, AuthorId = author, Text = "comment " + index });
        db.Add(new FeedNotification { RecipientId = reader, ActorId = author, Kind = "heart", PostId = post.PostId, SourceEventId = "fixture:" + index });
        db.Add(new ContentReport { ReporterId = person.Id.Value, PostId = post.PostId, Reason = "spam" });
        db.Add(new FeedRelationship { ActorId = person.Id.Value, TargetId = post.PostId, Kind = "like" });
      }
      await db.SaveChangesAsync(Ct);
    }
    var watch = System.Diagnostics.Stopwatch.StartNew();
    var feedPage = await Run(reader, s => s.Feed(new(Limit: 20), Ct));
    watch.Stop();
    output.WriteLine($"Feed fixture: 101 posts, 100 comments/likes/reports/notifications; 20-post page loaded in {watch.Elapsed.TotalMilliseconds:F1} ms.");
    Assert.Equal(20, feedPage.Items.Count);
    var people = await Run(reader, s => s.People("Fixture", null, 20, Ct));
    var nextPeople = await Run(reader, s => s.People("Fixture", people.NextCursor, 20, Ct));
    Assert.Empty(people.Items.Select(x => x.Id).Intersect(nextPeople.Items.Select(x => x.Id)));
    Assert.Equal(20, nextPeople.Items.Count);
    var comments = await Run(reader, s => s.Comments(post.PostId, false, null, 20, Ct));
    var nextComments = await Run(reader, s => s.Comments(post.PostId, false, comments.NextCursor, 20, Ct));
    Assert.Empty(comments.Items.Select(x => x.Id).Intersect(nextComments.Items.Select(x => x.Id)));
    Assert.Equal(20, nextComments.Items.Count);
    var notices = await Run(reader, s => s.Notifications(null, 20, Ct));
    var nextNotices = await Run(reader, s => s.Notifications(notices.NextCursor, 20, Ct));
    Assert.Empty(notices.Items.Select(x => x.Id).Intersect(nextNotices.Items.Select(x => x.Id)));
    Assert.Equal(20, nextNotices.Items.Count);
    var reports = await Run(admin, s => s.Reports(null, null, 20, Ct));
    var nextReports = await Run(admin, s => s.Reports(null, reports.NextCursor, 20, Ct));
    Assert.Empty(reports.Items.Select(x => x.Id).Intersect(nextReports.Items.Select(x => x.Id)));
    Assert.Equal(20, nextReports.Items.Count);
    var likes = await Run(reader, s => s.Likes(post.PostId, null, 20, Ct));
    var nextLikes = await Run(reader, s => s.Likes(post.PostId, likes.NextCursor, 20, Ct));
    Assert.Empty(likes.Items.Select(x => x.Id).Intersect(nextLikes.Items.Select(x => x.Id)));
    Assert.Equal(20, nextLikes.Items.Count);
    await Assert.ThrowsAsync<FeedException>(() => Run(admin, s => s.Feed(new(Status: "99"), Ct, admin: true)));
    await Assert.ThrowsAsync<FeedException>(() => Run(reader, s => s.Feed(new(Mode: "nearby", Latitude: 13, Longitude: 100, RadiusKm: double.NaN), Ct)));
  }

  [Fact]
  public async Task Read_all_snapshot_preserves_notifications_arriving_after_cutoff()
  {
    var post = await Create();
    await Run(reader, s => s.AddComment(post.PostId, new("before snapshot", null, []), "before", Ct));
    var snapshot = await Run(author, s => s.Notifications(null, 20, Ct));
    var previous = Assert.Single(snapshot.Items);
    Assert.Equal(1, snapshot.UnreadCount);

    await Run(reader, s => s.AddComment(post.PostId, new("after snapshot", null, []), "after", Ct));
    await Run(author, s => s.ReadAll(new(snapshot.Cutoff), Ct));
    var current = await Run(author, s => s.Notifications(null, 20, Ct));
    Assert.Equal(1, current.UnreadCount);
    Assert.NotNull(Assert.Single(current.Items, x => x.Id == previous.Id).ReadAt);
    var later = Assert.Single(current.Items, x => x.Id != previous.Id);
    Assert.True(later.CreatedAt > snapshot.Cutoff);
    Assert.Null(later.ReadAt);
  }
}


