namespace Cozy.Contracts.Features.Chat.ReplaySocialWork;

public sealed class ReplaySocialWorkValidator : AbstractValidator<ReplaySocialWorkCommand>
{
  public ReplaySocialWorkValidator() =>
    RuleFor(x => x.Reason).Must(reason => !string.IsNullOrWhiteSpace(reason) && reason.Length <= 1000);
}
