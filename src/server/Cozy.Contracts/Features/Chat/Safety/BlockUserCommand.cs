namespace Cozy.Contracts.Features.Chat.Safety;

public sealed record BlockUserCommand(Guid TargetUserId) : IRequest<Result<OperationReceipt>>
{
  public const string RouteTemplate = "api/v1/chat/blocks";
  public const string RouteName = "chat.block-user";
}

public sealed class BlockUserValidator : AbstractValidator<BlockUserCommand>
{
  public BlockUserValidator() => RuleFor(x => x.TargetUserId).NotEmpty();
}
