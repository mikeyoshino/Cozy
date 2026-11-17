namespace Cozy.Features.Identity;

using Cozy.Platform.Http;

public enum IdentityErrorCode
{
  [ApiError(404, "ไม่พบผู้ใช้นี้")] UserNotFound = 1000,
  [ApiError(422, "เบอร์โทรไม่ถูกต้อง")] PhoneInvalid = 1001,
  [ApiError(422, "รหัส OTP ไม่ถูกต้อง")] OtpInvalid = 1002
}
