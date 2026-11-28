namespace Cozy.Mobile.Core.Social;

using Cozy.Mobile.Core.Api;
using Cozy.Contracts.Features.Chat;
using Cozy.Contracts.Features.Chat.SendMessage;
using Cozy.Contracts.Features.Media;

public sealed class SocialSender(ISocialApi api, SendJournal journal, SocialSession session)
{
  private readonly SemaphoreSlim _gate = new(1, 1);
  public async Task<ApiResult<MessageDto>> RetryAsync(PendingSend draft, IProgress<string>? progress, CancellationToken ct)
  {
    var account = session.AccountId;
    var generation = session.Generation;
    using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, session.Lifetime);
    ct = linked.Token;
    await _gate.WaitAsync(ct);
    try
    {
      if (draft.UploadBytes is { } bytes)
      {
        progress?.Report(SocialText.Get("social.uploading_private"));
        var create = await api.CreateImageAsync(draft.ConversationId, new CreateMediaUpload(draft.UploadFileName ?? "photo",
          draft.UploadContentType!, bytes.LongLength), draft.ClientMessageId.ToString("N"), ct);
        if (!create.Success || create.Data is null) return Failure(create.HttpStatus, create.Message);
        var previous = await api.ImageStatusAsync(draft.ConversationId, create.Data.Id, ct);
        if (previous.Data is { State: "Failed", Retryable: true } failed)
          await api.RetryImageAsync(draft.ConversationId, create.Data.Id, failed.Version, ct);
        await using var stream = new MemoryStream(bytes, false);
        var upload = await api.UploadImageAsync(draft.ConversationId, create.Data.Id, stream, draft.UploadContentType!, ct);
        if (!upload.Success) return Failure(upload.HttpStatus, upload.Message);
        var status = await api.CompleteImageAsync(draft.ConversationId, create.Data.Id, ct);
        progress?.Report(SocialText.Get("social.processing_private"));
        for (var i = 0; i < 90 && status.Success && status.Data?.State is "Uploaded" or "Processing" or "Pending"; i++)
        {
          await Task.Delay(TimeSpan.FromSeconds(1), ct);
          status = await api.ImageStatusAsync(draft.ConversationId, create.Data.Id, ct);
        }
        if (!status.Success || status.Data?.State != "Ready") return Failure(503, SocialText.Get("social.error.retry"));
        draft = draft with { AttachmentId = create.Data.Id };
      }
      progress?.Report(SocialText.Get("social.saving"));
      var result = await api.SendAsync(new SendMessageCommand(draft.ConversationId, draft.ClientMessageId, draft.Text, draft.AttachmentId), ct);
      if (result.Success && result.Data is { } saved && session.Current(generation) &&
          saved.ClientMessageId == draft.ClientMessageId && saved.ConversationId == draft.ConversationId)
        await journal.SavedAsync(account, draft.ClientMessageId, ct);
      return result;
    }
    finally { _gate.Release(); }
  }
  private static ApiResult<MessageDto> Failure(int? status, string? message) =>
    ApiResult<MessageDto>.Fail(1905, SocialText.Error(status), httpStatus: status ?? 503);
}
