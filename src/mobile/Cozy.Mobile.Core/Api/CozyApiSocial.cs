namespace Cozy.Mobile.Core.Api;

using Cozy.Contracts.Features.Chat;
using Cozy.Contracts.Features.Chat.GetMessages;
using Cozy.Contracts.Features.Chat.GetReceipts;
using Cozy.Contracts.Features.Chat.ListConversations;
using Cozy.Contracts.Features.Chat.MarkRead;
using Cozy.Contracts.Features.Chat.SendMessage;
using Cozy.Contracts.Features.Chat.StartDirect;
using Cozy.Contracts.Features.Chat.Safety;
using Cozy.Contracts.Features.Media;
using Cozy.Contracts.Features.Parties;
using Cozy.Contracts.Features.Parties.CreateParty;
using Cozy.Contracts.Features.Push;

public sealed partial class CozyApi : ISocialApi
{
  private static string Page(string? cursor) => cursor is null ? "" : $"&cursor={Uri.EscapeDataString(cursor)}";
  private static string Images(Guid room, Guid id) => $"api/v1/chat/conversations/{room:D}/attachments/{id:D}";
  public Task<ApiResult<ConversationPage>> ConversationsAsync(string section, string? cursor, CancellationToken ct) =>
    GetAsync<ConversationPage>(new ListConversationsQuery(Cursor: cursor, Limit: 30, Section: section).Path, ct);
  public Task<ApiResult<ConversationDto>> StartDirectAsync(Guid user, CancellationToken ct) =>
    PostAsync<ConversationDto>("api/v1/chat/direct", new StartDirectCommand(user), ct);
  public Task<ApiResult<ConversationDto>> ConversationAsync(Guid room, CancellationToken ct) => GetAsync<ConversationDto>($"api/v1/chat/conversations/{room:D}", ct);
  public Task<ApiResult<MessagePage>> MessagesAsync(Guid room, string? before, long? after, CancellationToken ct) =>
    GetAsync<MessagePage>(new GetMessagesQuery(room, before, after, 50).Path, ct);
  public Task<ApiResult<MessageDto>> SendAsync(SendMessageCommand command, CancellationToken ct) =>
    PostAsync<MessageDto>($"api/v1/chat/conversations/{command.ConversationId:D}/messages", command, ct);
  public Task<ApiResult<ReadReceiptDto>> ReadAsync(Guid room, long sequence, CancellationToken ct) =>
    PostAsync<ReadReceiptDto>($"api/v1/chat/conversations/{room:D}/read", new MarkReadCommand(room, sequence), ct);
  public Task<ApiResult<ReceiptPage>> ReceiptsAsync(Guid room, long sequence, string? cursor, CancellationToken ct) =>
    GetAsync<ReceiptPage>(new GetReceiptsQuery(room, sequence, cursor).Path, ct);
  public Task<ApiResult<PartyPage>> PartiesAsync(string section, string? cursor, CancellationToken ct) =>
    GetAsync<PartyPage>($"api/v1/parties?section={Uri.EscapeDataString(section)}&limit=30{Page(cursor)}", ct);
  public Task<ApiResult<PartyDto>> PartyAsync(Guid id, CancellationToken ct) => GetAsync<PartyDto>($"api/v1/parties/{id:D}", ct);
  public Task<ApiResult<PartyDto>> CreatePartyAsync(CreatePartyCommand command, CancellationToken ct) => PostAsync<PartyDto>("api/v1/parties", command, ct);
  public Task<ApiResult<PartyDto>> ChangePartyAsync(Guid id, string action, Guid? target, CancellationToken ct) =>
    PostAsync<PartyDto>(target is not null ? $"api/v1/parties/{id:D}/requests/{target:D}/{action}"
      : action == "request" ? $"api/v1/parties/{id:D}/requests" : $"api/v1/parties/{id:D}/{action}", new { }, ct);
  public Task<ApiResult<PartyMemberPage>> PartyMembersAsync(Guid id, bool requests, string? cursor, CancellationToken ct) =>
    GetAsync<PartyMemberPage>($"api/v1/parties/{id:D}/{(requests ? "requests" : "members")}?limit=30{Page(cursor)}", ct);
  public Task<ApiResult<OperationReceipt>> BlockAsync(Guid user, CancellationToken ct) =>
    PostAsync<OperationReceipt>("api/v1/chat/blocks", new BlockUserCommand(user), ct);
  public Task<ApiResult<ModerationReportDto>> ReportAsync(ReportUserCommand command, CancellationToken ct) =>
    PostAsync<ModerationReportDto>("api/v1/chat/reports", command, ct);
  public Task<ApiResult<AttachmentUploadDto>> CreateImageAsync(Guid room, CreateMediaUpload command, string nonce, CancellationToken ct) =>
    SendAsync<AttachmentUploadDto>(HttpMethod.Post, $"api/v1/chat/conversations/{room:D}/attachments", command, ct, nonce);
  public Task<ApiResult<bool>> UploadImageAsync(Guid room, Guid id, Stream data, string contentType, CancellationToken ct)
  {
    var content = new StreamContent(data);
    content.Headers.ContentType = new(contentType);
    return SendAsync<bool>(HttpMethod.Put, $"{Images(room, id)}/content", content, ct);
  }
  public Task<ApiResult<AttachmentStatusDto>> CompleteImageAsync(Guid room, Guid id, CancellationToken ct) =>
    PostAsync<AttachmentStatusDto>($"{Images(room, id)}/complete", new { }, ct);
  public Task<ApiResult<AttachmentStatusDto>> ImageStatusAsync(Guid room, Guid id, CancellationToken ct) =>
    GetAsync<AttachmentStatusDto>($"{Images(room, id)}/status", ct);
  public Task<ApiResult<bool>> RetryImageAsync(Guid room, Guid id, long version, CancellationToken ct) =>
    PostAsync<bool>($"{Images(room, id)}/retry", new RetryMediaRequest("Retry own private image", version), ct);
  public Task<byte[]> ImageAsync(Guid room, Guid id, CancellationToken ct) =>
    httpClient.GetByteArrayAsync($"{Images(room, id)}/content?variant=medium", ct);
  public string PublicPhotoUri(Guid id) => new Uri(httpClient.BaseAddress!, $"api/v1/profiles/photos/{id:D}/content").AbsoluteUri;
  public Task<ApiResult<PushCapabilityDto>> PushCapabilityAsync(CancellationToken ct) => GetAsync<PushCapabilityDto>("api/v1/push/capability", ct);
  public Task<ApiResult<PushDeviceDto>> RegisterDeviceAsync(RegisterPushDevice device, CancellationToken ct) => SendAsync<PushDeviceDto>(HttpMethod.Put, "api/v1/push/devices", device, ct);
  public Task<ApiResult<bool>> RemoveDeviceAsync(Guid id, string installationSecret, long revision, CancellationToken ct) =>
    SendAsync<bool>(HttpMethod.Delete, $"api/v1/push/devices/{id:D}", new { installationSecret, revision }, ct);
  public Task<ApiResult<MediaUploadSession>> CreateProfilePhotoAsync(CreateMediaUpload command, string nonce, CancellationToken ct) =>
    SendAsync<MediaUploadSession>(HttpMethod.Post, "api/v1/profiles/me/photos/uploads", command, ct, nonce);
  public Task<ApiResult<bool>> UploadProfilePhotoAsync(Guid id, Stream data, string contentType, CancellationToken ct)
  {
    var content = new StreamContent(data); content.Headers.ContentType = new(contentType);
    return SendAsync<bool>(HttpMethod.Put, $"api/v1/profiles/me/photos/{id:D}/content", content, ct);
  }
  public Task<ApiResult<MediaStatusDetails>> CompleteProfilePhotoAsync(Guid id, CancellationToken ct) =>
    PostAsync<MediaStatusDetails>($"api/v1/profiles/me/photos/{id:D}/complete", new { }, ct);
  public Task<ApiResult<MediaStatusDetails>> ProfilePhotoStatusAsync(Guid id, CancellationToken ct) =>
    GetAsync<MediaStatusDetails>($"api/v1/profiles/me/photos/{id:D}/status", ct);
  public Task<ApiResult<bool>> RetryProfilePhotoAsync(Guid id, long expectedVersion, CancellationToken ct) =>
    PostAsync<bool>($"api/v1/profiles/me/photos/{id:D}/retry", new { expectedVersion }, ct);
  public Task<ApiResult<OperationReceipt>> PublishProfilePhotoAsync(Guid id, int position, bool avatar, CancellationToken ct) =>
    PostAsync<OperationReceipt>($"api/v1/profiles/me/photos/{id:D}/publish", new { position, avatar }, ct);
  public Task<ApiResult<bool>> RemoveProfilePhotoAsync(Guid id, CancellationToken ct) =>
    SendAsync<bool>(HttpMethod.Delete, $"api/v1/profiles/me/photos/{id:D}", null, ct);
}
