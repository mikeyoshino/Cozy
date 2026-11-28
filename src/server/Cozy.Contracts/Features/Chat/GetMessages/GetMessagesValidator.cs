namespace Cozy.Contracts.Features.Chat.GetMessages;

public sealed class GetMessagesValidator : AbstractValidator<GetMessagesQuery>
{
  public GetMessagesValidator()
  {
    RuleFor(query => query.ConversationId).NotEmpty();
    RuleFor(query => query.Limit).InclusiveBetween(1, 100);
    RuleFor(query => query.AfterSequence).GreaterThanOrEqualTo(0);
    RuleFor(query => query.Before).Must(cursor => cursor is null || (!string.IsNullOrWhiteSpace(cursor) && cursor.Length <= 1024));
    RuleFor(query => query).Must(query => query.Before is null || query.AfterSequence is null)
      .WithMessage("Before and AfterSequence cannot be used together.");
  }
}
