namespace Cozy.Application.Common;

/// <summary>Codes shared by every feature (1xx / 5xx). Feature-specific codes live in their slice.</summary>
public enum CommonErrorCode
{
  [ApiError(400, "ข้อมูลไม่ถูกต้อง")] ValidationFailed = 100,
  [ApiError(401, "กรุณาเข้าสู่ระบบ")] Unauthorized = 101,
  [ApiError(403, "ไม่มีสิทธิ์เข้าถึงข้อมูลนี้")] Forbidden = 102,
  [ApiError(404, "ไม่พบข้อมูลที่ระบุ")] NotFound = 103,
  [ApiError(409, "ข้อมูลขัดแย้งกับสถานะปัจจุบัน")] Conflict = 104,
  [ApiError(500, "เกิดข้อผิดพลาดภายในระบบ")] Unexpected = 500
}
