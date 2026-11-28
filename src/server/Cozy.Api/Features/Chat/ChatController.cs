namespace Cozy.Api.Features.Chat;

using Cozy.Contracts.Features.Chat.StartDirect;
using Cozy.Contracts.Features.Chat.SendMessage;
using Cozy.Contracts.Features.Chat;
using Cozy.Contracts.Features.Chat.GetMessages;
using Cozy.Contracts.Features.Chat.ListConversations;
using Cozy.Contracts.Features.Chat.MarkRead;
using Cozy.Contracts.Features.Chat.GetReceipts;
using Cozy.Contracts.Features.Chat.GetConversation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Authorize]
public sealed class ChatController(ISender sender) : ApiControllerBase
{
  [HttpGet(GetConversationQuery.RouteTemplate)]
  [EndpointName(GetConversationQuery.RouteName)]
  public async Task<IActionResult> GetConversation(Guid conversationId, CancellationToken ct) =>
    ToActionResult(await sender.Send(new GetConversationQuery(conversationId), ct));
  [HttpPost(MarkReadCommand.RouteTemplate)]
  [EndpointName(MarkReadCommand.RouteName)]
  public async Task<IActionResult> MarkRead(Guid conversationId, [FromBody] MarkReadCommand command, CancellationToken cancellationToken)
  {
    if (command.ConversationId != Guid.Empty && command.ConversationId != conversationId)
      return ToActionResult<ReadReceiptDto>(ApiError.From(CommonErrorCode.ValidationFailed));
    return ToActionResult(await sender.Send(command with { ConversationId = conversationId }, cancellationToken));
  }

  [HttpGet(GetReceiptsQuery.RouteTemplate)]
  [EndpointName(GetReceiptsQuery.RouteName)]
  public async Task<IActionResult> GetReceipts(Guid conversationId, [FromQuery] GetReceiptsQuery query, CancellationToken cancellationToken)
  {
    if (query.ConversationId != Guid.Empty && query.ConversationId != conversationId)
      return ToActionResult<ReceiptPage>(ApiError.From(CommonErrorCode.ValidationFailed));
    if (query.Cursor is null && Request.Query.ContainsKey("cursor")) query = query with { Cursor = "" };
    return ToActionResult(await sender.Send(query with { ConversationId = conversationId }, cancellationToken));
  }

  [HttpGet(ListConversationsQuery.RouteTemplate)]
  [EndpointName(ListConversationsQuery.RouteName)]
  public async Task<IActionResult> ListConversations(
    [FromQuery] ListConversationsQuery query, CancellationToken cancellationToken)
  {
    // MVC's empty-string normalization must not turn an explicit cursor into an absent one.
    if (query.Cursor is null && Request.Query.ContainsKey("cursor"))
      query = query with { Cursor = "" };
    return ToActionResult(await sender.Send(query, cancellationToken));
  }

  [HttpGet(GetMessagesQuery.RouteTemplate)]
  [EndpointName(GetMessagesQuery.RouteName)]
  public async Task<IActionResult> GetMessages(
    [FromRoute] Guid conversationId, [FromQuery] GetMessagesQuery query, CancellationToken cancellationToken)
  {
    if (query.ConversationId != Guid.Empty && query.ConversationId != conversationId)
      return ToActionResult<MessagePage>(ApiError.From(CommonErrorCode.ValidationFailed));
    if (query.Before is null && Request.Query.ContainsKey("before"))
      query = query with { Before = "" };
    return ToActionResult(await sender.Send(query with { ConversationId = conversationId }, cancellationToken));
  }

  [HttpPost(StartDirectCommand.RouteTemplate)]
  [EndpointName(StartDirectCommand.RouteName)]
  public async Task<IActionResult> StartDirect([FromBody] StartDirectCommand command, CancellationToken cancellationToken) =>
    ToActionResult(await sender.Send(command, cancellationToken));

  [HttpPost(SendMessageCommand.RouteTemplate)]
  [EndpointName(SendMessageCommand.RouteName)]
  public async Task<IActionResult> SendMessage(
    [FromRoute] Guid conversationId, [FromBody] SendMessageCommand command, CancellationToken cancellationToken)
  {
    if (command.ConversationId != Guid.Empty && command.ConversationId != conversationId)
      return ToActionResult<MessageDto>(ApiError.From(CommonErrorCode.ValidationFailed));
    return ToActionResult(await sender.Send(command with { ConversationId = conversationId }, cancellationToken));
  }
}
