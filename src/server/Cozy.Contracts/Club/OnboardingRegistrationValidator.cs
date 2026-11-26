namespace Cozy.Contracts.Club;

using System.Net.Mail;

public sealed class OnboardingRegistrationValidator : AbstractValidator<OnboardingRegistration>
{
  public OnboardingRegistrationValidator()
  {
    RuleFor(input => input.Email).Must(IsEmail)
      .WithMessage("Enter a valid email address of up to 254 characters.");
    RuleFor(input => input.Password).Must(value => value is { Length: >= 8 and <= 128 })
      .WithMessage("Use a password between 8 and 128 characters.");
    RuleFor(input => input.ConfirmPassword).Must((input, value) => value is not null && value == input.Password)
      .WithMessage("Enter the same password in both fields.");
    RuleFor(input => input.VenueName).Must(value => IsText(value, 160))
      .WithMessage("Enter a venue name of up to 160 characters.");
    RuleFor(input => input.VenueType).Must(value => value is "nightclub" or "bar" or "live-music" or "other")
      .WithMessage("Choose a venue type.");
    RuleFor(input => input.Address).Must(value => IsText(value, 500))
      .WithMessage("Enter an address of up to 500 characters.");
    RuleFor(input => input.Latitude).Must(value => value is >= -90 and <= 90)
      .WithMessage("Choose a location with a latitude between -90 and 90.");
    RuleFor(input => input.Longitude).Must(value => value is >= -180 and <= 180)
      .WithMessage("Choose a location with a longitude between -180 and 180.");
  }

  internal static bool IsEmail(string? value)
  {
    var email = value?.Trim();
    return email is { Length: > 0 and <= 254 } && !email.Any(char.IsControl)
      && MailAddress.TryCreate(email, out var parsed) && parsed.Address == email;
  }

  private static bool IsText(string? value, int max)
  {
    var text = value?.Trim();
    return !string.IsNullOrEmpty(text) && text.Length <= max && !text.Contains('\0');
  }
}

public sealed class OnboardingLoginValidator : AbstractValidator<OnboardingLogin>
{
  public OnboardingLoginValidator()
  {
    RuleFor(input => input.Email).Must(OnboardingRegistrationValidator.IsEmail)
      .WithMessage("Enter a valid email address.");
    RuleFor(input => input.Password).Must(value => value is { Length: > 0 and <= 128 })
      .WithMessage("Enter your password.");
  }
}
