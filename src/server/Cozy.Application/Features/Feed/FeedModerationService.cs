namespace Cozy.Application.Features.Feed;

using Cozy.Contracts.Features.Feed.V2;
using Cozy.Domain.Features.Media;
using System.Text.Json;

public sealed partial class FeedService
{
  public Task<ContentReport> Report(Guid id, ReportInput request, string? key, CancellationToken ct) => Once("report:" + id, key, request, async () =>
  {
    if (request.Reason is not ("harassment" or "hate" or "spam" or "privacy" or "other"))
    {
      throw new FeedException("Unknown report reason.");
    }

    var existing = await Query<ContentReport>().SingleOrDefaultAsync(x => x.PostId == id && x.ReporterId == Actor, ct);
    if (existing != null)
    {
      return existing;
    }

    await PostAsync(id, ct);
    var report = new ContentReport
    {
      PostId = id,
      ReporterId = Actor,
      Reason = request.Reason
    }
   ;
    Repo<ContentReport>().Add(report);
    await Set(id, "hide", true, ct);
    return report;

  }, ct);

  public async Task<PostDetails> AdminPost(Guid id, CancellationToken ct) => await Details(await PostAsync(id, ct, admin: true), ct);

  public async Task<CursorPage<ContentReport>> Reports(string? status, string? cursor, int limit, CancellationToken ct)
  {
    await Admin(ct);
    if (!string.IsNullOrEmpty(status) && status is not ("Open" or "Assigned" or "Resolved"))
    {
      throw new FeedException("Unknown report status.");
    }
    var rows = Query<ContentReport>().Where(x => status == null || status == "" || x.Status == status);
    return await QueryPage(rows, x => x.CreatedAt, x => x.Id, x => x.Id,
      key => key, "reports:" + status, cursor, limit, ct);
  }

  public async Task<ContentReport> ReportDetail(Guid id, CancellationToken ct)
  {
    await Admin(ct);
    return await Repo<ContentReport>().FindAsync(x => x.Id == id, ct) ?? throw new FeedException("Report unavailable.", 404);
  }

  private void Audit(Guid target, string permission, string before, string after, string reason)
  {
    if (string.IsNullOrWhiteSpace(reason) || reason.Length > 1000)
    {
      throw new FeedException("A moderation reason is required (maximum 1000 characters).");
    }
    Repo<ModerationAudit>().Add(new()
    {
      ActorId = Actor,
      TargetId = target,
      Permission = permission,
      Before = before,
      After = after,
      Reason = reason
    });
  }

  public Task<PostState> Moderate(Guid id, ModerationInput request, bool restore, CancellationToken ct) => Write(async () =>
  {
    await locks.LockAsync("post:" + id, ct);
    var post = await PostAsync(id, ct, admin: true);
    CheckVersion(post.Version, request.ExpectedVersion);
    var before = post.Status.ToString();
    if (restore && await Query<MediaAsset>().AnyAsync(x => x.PostId == id && x.Status != MediaStatus.Ready, ct))
    {
      throw new FeedException("All attached media must be ready before restoring.", 409);
    }
    post.Moderate(restore);
    Audit(id, "FeedPostsModerate", before, post.Status.ToString(), request.Reason);
    return new PostState(id, post.Status.ToString(), post.Version, [], false);
  }, ct);

  public Task<ContentReport> ManageReport(Guid id, ModerationInput request, bool assign, CancellationToken ct) => Write(async () =>
  {
    var report = await ReportDetail(id, ct);
    CheckVersion(report.Version, request.ExpectedVersion);
    var before = System.Text.Json.JsonSerializer.Serialize(report);
    if (assign)
    {
      if (request.ReviewerId is not { }
      reviewer || !await Query<User>().AnyAsync(x => x.Id == new UserId(reviewer) && x.Role == UserRole.Admin, ct))
      {
        throw new FeedException("Reviewer must be a platform administrator.");
      }
      report.ReviewerId = request.ReviewerId;
      report.Status = "Assigned";
    }
    else
    {
      if (request.Decision is not ("dismiss" or "remove"))
      {
        throw new FeedException("Decision must be dismiss or remove.");
      }
      if (request.Decision == "remove")
      {
        await locks.LockAsync("post:" + report.PostId, ct);
        var post = await PostAsync(report.PostId, ct, admin: true);
        if (post.Status == PostStatus.Published)
        {
          post.Moderate(false);
          Audit(post.Id.Value, "FeedPostsModerate", "Published", "Removed", request.Reason);
        }
      }
      report.Status = "Resolved";
      report.Resolution = request.Decision;
    }
    report.Version++;
    Audit(id, "FeedReportsManage", before, System.Text.Json.JsonSerializer.Serialize(report), request.Reason);
    return report;
  }, ct);

  public async Task<IReadOnlyList<ModerationAudit>> Audits(Guid id, CancellationToken ct)
  {
    await Admin(ct);
    return await Query<ModerationAudit>().Where(x => x.TargetId == id).OrderByDescending(x => x.Timestamp).ToListAsync(ct);
  }

}
