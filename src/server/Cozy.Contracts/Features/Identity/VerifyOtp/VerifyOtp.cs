namespace Cozy.Features.Identity.VerifyOtp;

public static class VerifyOtp
{
  public static class Route
  {
    public const string Pattern = "api/v1/auth/otp/verify";
    public const string Name = "auth.verify-otp";
  }

  public sealed record Command(string PhoneNumber, string OtpCode, string? DisplayName)
    : IRequest<Result<Response>>;

  public sealed record Response(string AccessToken, string RefreshToken, UserDto User);

  public sealed record UserDto(Guid Id, string PhoneNumber, string DisplayName, string Role, bool IsVerified);

  public sealed class Validator : AbstractValidator<Command>
  {
    public Validator()
    {
      RuleFor(command => command.PhoneNumber)
        .NotEmpty()
        .Matches(@"^\+?[0-9]{9,15}$")
        .WithMessage("phone number is invalid");

      RuleFor(command => command.OtpCode).NotEmpty().Length(6);
    }
  }
}
