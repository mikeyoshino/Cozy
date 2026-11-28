namespace Cozy.Contracts.Features.Chat.SendMessage;

using System.Text;

public sealed class SendMessageValidator : AbstractValidator<SendMessageCommand>
{
  public SendMessageValidator()
  {
    RuleFor(command => command.ConversationId).NotEmpty();
    RuleFor(command => command.ClientMessageId).NotEmpty();
    RuleFor(command => command.AttachmentId).Must(id => id != Guid.Empty);
    RuleFor(command => command.Text).Must(text => text is null || text.EnumerateRunes().Count() <= 4000)
      .WithMessage("Text must not exceed 4000 Unicode code points.");
    RuleFor(command => command).Must(command => !string.IsNullOrWhiteSpace(command.Text) || command.AttachmentId is not null)
      .WithMessage("A message must contain text or an attachment.");
  }
}
