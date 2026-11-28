namespace Cozy.Mobile.Core.Api;

using Cozy.Contracts.Features.Chat;
using Cozy.Contracts.Features.Chat.SendMessage;
using Cozy.Contracts.Features.Chat.Safety;
using Cozy.Contracts.Features.Parties;
using Cozy.Contracts.Features.Parties.CreateParty;
using Cozy.Contracts.Features.Media;
using Cozy.Contracts.Features.Push;

public interface ISocialApi
{
  Task<ApiResult<ConversationPage>> ConversationsAsync(string section, string? cursor, CancellationToken ct);
  Task<ApiResult<ConversationDto>> StartDirectAsync(Guid user, CancellationToken ct);
  Task<ApiResult<ConversationDto>> ConversationAsync(Guid room, CancellationToken ct);
  Task<ApiResult<MessagePage>> MessagesAsync(Guid room, string? before, long? after, CancellationToken ct);
  Task<ApiResult<MessageDto>> SendAsync(SendMessageCommand command, CancellationToken ct);
  Task<ApiResult<ReadReceiptDto>> ReadAsync(Guid room, long sequence, CancellationToken ct);
  Task<ApiResult<ReceiptPage>> ReceiptsAsync(Guid room, long sequence, string? cursor, CancellationToken ct);
  Task<ApiResult<PartyPage>> PartiesAsync(string section, string? cursor, CancellationToken ct);
  Task<ApiResult<PartyDto>> PartyAsync(Guid id, CancellationToken ct);
  Task<ApiResult<PartyDto>> CreatePartyAsync(CreatePartyCommand command, CancellationToken ct);
  Task<ApiResult<PartyDto>> ChangePartyAsync(Guid id, string action, Guid? target, CancellationToken ct);
  Task<ApiResult<PartyMemberPage>> PartyMembersAsync(Guid id, bool requests, string? cursor, CancellationToken ct);
  Task<ApiResult<OperationReceipt>> BlockAsync(Guid user, CancellationToken ct);
  Task<ApiResult<ModerationReportDto>> ReportAsync(ReportUserCommand command, CancellationToken ct);
  Task<ApiResult<AttachmentUploadDto>> CreateImageAsync(Guid room, CreateMediaUpload command, string nonce, CancellationToken ct);
  Task<ApiResult<bool>> UploadImageAsync(Guid room, Guid id, Stream data, string contentType, CancellationToken ct);
  Task<ApiResult<AttachmentStatusDto>> CompleteImageAsync(Guid room, Guid id, CancellationToken ct);
  Task<ApiResult<AttachmentStatusDto>> ImageStatusAsync(Guid room, Guid id, CancellationToken ct);
  Task<ApiResult<bool>> RetryImageAsync(Guid room, Guid id, long version, CancellationToken ct);
  Task<byte[]> ImageAsync(Guid room, Guid id, CancellationToken ct);
  string PublicPhotoUri(Guid id);
  Task<ApiResult<PushCapabilityDto>> PushCapabilityAsync(CancellationToken ct);
  Task<ApiResult<PushDeviceDto>> RegisterDeviceAsync(RegisterPushDevice device, CancellationToken ct);
  Task<ApiResult<bool>> RemoveDeviceAsync(Guid id, string installationSecret, long revision, CancellationToken ct);
  Task<ApiResult<MediaUploadSession>> CreateProfilePhotoAsync(CreateMediaUpload command, string nonce, CancellationToken ct);
  Task<ApiResult<bool>> UploadProfilePhotoAsync(Guid id, Stream data, string contentType, CancellationToken ct);
  Task<ApiResult<MediaStatusDetails>> CompleteProfilePhotoAsync(Guid id, CancellationToken ct);
  Task<ApiResult<MediaStatusDetails>> ProfilePhotoStatusAsync(Guid id, CancellationToken ct);
  Task<ApiResult<bool>> RetryProfilePhotoAsync(Guid id, long expectedVersion, CancellationToken ct);
  Task<ApiResult<OperationReceipt>> PublishProfilePhotoAsync(Guid id, int position, bool avatar, CancellationToken ct);
  Task<ApiResult<bool>> RemoveProfilePhotoAsync(Guid id, CancellationToken ct);
}
