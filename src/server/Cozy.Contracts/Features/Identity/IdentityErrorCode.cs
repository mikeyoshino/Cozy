namespace Cozy.Contracts.Features.Identity;


public enum IdentityErrorCode
{
  [ApiError(404, "User not found.")] UserNotFound = 1000,
  [ApiError(422, "The phone number is invalid.")] PhoneInvalid = 1001,
  [ApiError(422, "The one-time password is invalid.")] OtpInvalid = 1002
}
