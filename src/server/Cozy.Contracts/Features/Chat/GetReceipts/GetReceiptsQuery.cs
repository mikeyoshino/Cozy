namespace Cozy.Contracts.Features.Chat.GetReceipts;

using System.Globalization;
using System.Text.Json.Serialization;

public sealed record GetReceiptsQuery(Guid ConversationId, long Sequence, string? Cursor = null, int Limit = 30)
  : IRequest<Result<ReceiptPage>>
{
  public const string RouteTemplate = "api/v1/chat/conversations/{conversationId:guid}/receipts";
  public const string RouteName = "chat.get-receipts";
  [JsonIgnore]
  public string Path => $"api/v1/chat/conversations/{ConversationId:D}/receipts?sequence={Sequence.ToString(CultureInfo.InvariantCulture)}&limit={Limit.ToString(CultureInfo.InvariantCulture)}" +
    (Cursor is null ? "" : $"&cursor={Uri.EscapeDataString(Cursor)}");
}

public sealed class GetReceiptsValidator : AbstractValidator<GetReceiptsQuery>
{
  public GetReceiptsValidator()
  {
    RuleFor(x => x.ConversationId).NotEmpty();
    RuleFor(x => x.Sequence).GreaterThan(0);
    RuleFor(x => x.Limit).InclusiveBetween(1, 100);
    RuleFor(x => x.Cursor).Must(x => x is null || (!string.IsNullOrWhiteSpace(x) && x.Length <= 1024));
  }
}
