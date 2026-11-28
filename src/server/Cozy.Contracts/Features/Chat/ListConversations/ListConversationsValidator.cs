namespace Cozy.Contracts.Features.Chat.ListConversations;

public sealed class ListConversationsValidator : AbstractValidator<ListConversationsQuery>
{
  public ListConversationsValidator()
  {
    RuleFor(query => query.Limit).InclusiveBetween(1, 100);
    RuleFor(query => query.Section).Must(section => section is "established" or "incoming" or "waiting");
    RuleFor(query => query.Cursor).Must(cursor => cursor is null || (!string.IsNullOrWhiteSpace(cursor) && cursor.Length <= 1024));
  }
}
