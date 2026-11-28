namespace Cozy.Application.Features.Chat;

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cozy.Contracts.Features.Chat;
using Cozy.Domain.Features.Chat;

internal static class ChatPayload
{
  public static string? Normalize(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

  public static string Hash(string? text, Guid? attachmentId) =>
    Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { Text = text, AttachmentId = attachmentId })));

  public static MessageDto Dto(ChatMessage message) => new(message.Id, message.ConversationId, message.SenderId.Value,
    message.ClientMessageId, message.Sequence, message.SavedAt, message.Hidden ? "Message removed" : message.Text, message.Hidden ? null : message.AttachmentId);
}
