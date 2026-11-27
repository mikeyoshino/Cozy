namespace Cozy.Contracts.Features.Identity;


public enum IdentityErrorCode
{
  [ApiError(404, "User not found.")] UserNotFound = 1000,
  [ApiError(422, "The phone number is invalid.")] PhoneInvalid = 1001,
  [ApiError(422, "The one-time password is invalid.")] OtpInvalid = 1002,
  [ApiError(401, "The credentials are invalid.")] InvalidCredentials = 1003,
  [ApiError(409, "This identity is already registered.")] DuplicateIdentity = 1004,
  [ApiError(410, "The challenge has expired.")] ChallengeExpired = 1005,
  [ApiError(409, "The challenge is used or unavailable.")] ChallengeUsed = 1006,
  [ApiError(423, "The challenge is locked.")] ChallengeLocked = 1007,
  [ApiError(429, "Wait before requesting another code.")] OtpCooldown = 1008,
  [ApiError(503, "SMS delivery is unavailable.")] DeliveryUnavailable = 1009
}
