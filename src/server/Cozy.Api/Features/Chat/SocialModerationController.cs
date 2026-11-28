namespace Cozy.Api.Features.Chat;

using Cozy.Application.Abstractions;
using Cozy.Application.Features.Feed;
using Cozy.Contracts.Features.Chat;
using Cozy.Domain.Features.Chat;
using Cozy.Domain.Features.Feed;
using Cozy.Domain.Features.Identity;
using Cozy.Infrastructure.Features.Chat;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

public sealed record SocialModerationDecision(long ExpectedVersion, string Reason);

[ApiController, Authorize]
public sealed class SocialModerationController(IUnitOfWork work, ICurrentUser caller, ISocialTransactionLocks locks,
  PostgresSocialEvidence evidence) : ApiControllerBase
{
  private async Task Admin(CancellationToken ct)
  {
    if (!await work.Repository<User>().Query().AnyAsync(x => x.Id == new UserId(caller.UserId) && x.Role == UserRole.Admin, ct))
      throw new FeedException("Platform administrator permission required.", 403);
  }
  [HttpGet(SocialModerationRoutes.Evidence)]
  [EndpointName(SocialModerationRoutes.EvidenceName)]
  public async Task<IActionResult> Evidence(Guid id, CancellationToken ct)
  {
    var result = await evidence.InspectAsync(caller.UserId, id, ct);
    if (result.IsSuccess) Response.Headers.CacheControl = "private, no-store";
    return ToActionResult(result);
  }
  [HttpGet(SocialModerationRoutes.EvidenceImage)]
  [EndpointName(SocialModerationRoutes.EvidenceImageName)]
  public async Task<IActionResult> EvidenceImage(Guid id, [FromQuery] string variant = "medium", CancellationToken ct = default)
  {
    var authorization = await evidence.InspectImageAsync(caller.UserId, id, variant, ct);
    if (!authorization.IsSuccess) return ToActionResult(authorization);
    var stream = await evidence.OpenImageAsync(caller.UserId, id, authorization.Value!, ct);
    if (stream is null) return ToActionResult<MessageDto>(ApiError.From(CommonErrorCode.NotFound));
    Response.Headers.CacheControl = "private, no-store";
    Response.Headers.XContentTypeOptions = "nosniff";
    return File(stream, "image/webp");
  }
  [HttpGet(SocialModerationRoutes.List)]
  [EndpointName(SocialModerationRoutes.ListName)]
  public async Task<IActionResult> List([FromQuery] int page = 1, [FromQuery] int limit = 30, CancellationToken ct = default)
  {
    await Admin(ct);
    if (page is < 1 or > 10000 || limit is < 1 or > 100) throw new FeedException("Invalid pagination.", 400);
    var rows = await work.Repository<SocialReport>().Query().Where(x => x.State != "Resolved")
      .OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).Skip((page - 1) * limit).Take(limit).ToArrayAsync(ct);
    return ToActionResult<ModerationPage>(new ModerationPage(rows.Select(PostgresSocialSafety.Dto).ToArray(), null));
  }
  [HttpPost(SocialModerationRoutes.Decide)]
  [EndpointName(SocialModerationRoutes.DecideName)]
  public async Task<IActionResult> Decide(Guid id, string operation, SocialModerationDecision decision, CancellationToken ct)
  {
    var action = operation;
    await Admin(ct);
    if (action is not ("claim" or "resolve" or "restrict" or "hide-attachment") || string.IsNullOrWhiteSpace(decision.Reason) || decision.Reason.Length > 1000)
      throw new FeedException("A valid moderation action and reason are required.", 400);
    await work.ExecuteInTransactionAsync(async () =>
    {
      await locks.LockAsync($"social-report:{id:N}", ct);
      var report = await work.Repository<SocialReport>().FindByKeyAsync([id], ct) ?? throw new FeedException("Report not found.", 404);
      if (report.Version != decision.ExpectedVersion || (report.AssignedAdminId is { } assigned && assigned != new UserId(caller.UserId)))
        throw new FeedException("Report is already claimed or out of date.", 409);
      var before = report.State;
      if (action == "claim") report.Claim(new UserId(caller.UserId));
      else
      {
        if (report.AssignedAdminId != new UserId(caller.UserId)) throw new FeedException("Claim the report first.", 409);
        if (action == "restrict")
        {
          await locks.LockProfileAsync(report.TargetUserId.Value, ct);
          (await work.Repository<User>().FindByKeyAsync([report.TargetUserId], ct))!.RestrictSocial();
        }
        if (action == "hide-attachment")
        {
          if (report.MessageId is null) throw new FeedException("Report has no message.", 409);
          await locks.LockAsync($"conversation:{report.ConversationId:N}", ct);
          var message = (await work.Repository<ChatMessage>().FindByKeyAsync([report.MessageId.Value], ct))!;
          message.Hide();
          if (message.AttachmentId is { } attachment)
            (await work.Repository<ChatAttachment>().FindByKeyAsync([attachment], ct))!.Delete();
          work.Repository<ChatOutbox>().Add(ChatOutbox.ContentHidden(message, DateTimeOffset.UtcNow, Cozy.Application.Common.Diagnostics.MediaTraceContext.FormatCurrent()));
        }
        report.Resolve();
      }
      work.Repository<ModerationAudit>().Add(new() { ActorId = caller.UserId, TargetId = report.Id, Permission = "SocialModeration",
        Before = before, After = action, Reason = decision.Reason.Trim() });
      await work.SaveChangesAsync(ct);
      return true;
    }, ct);
    return ToActionResult<OperationReceipt>(new OperationReceipt(true));
  }
}
