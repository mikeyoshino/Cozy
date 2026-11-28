namespace Cozy.Contracts.Features.Chat.StartDirect;

public sealed class StartDirectValidator : AbstractValidator<StartDirectCommand>
{
  public StartDirectValidator() => RuleFor(command => command.RecipientId).NotEmpty();
}
