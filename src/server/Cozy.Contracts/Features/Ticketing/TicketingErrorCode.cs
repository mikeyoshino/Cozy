namespace Cozy.Features.Ticketing;

using Cozy.Platform.Http;

public enum TicketingErrorCode
{
  [ApiError(404, "ไม่พบประเภทตั๋วที่ระบุ")] TicketTypeNotFound = 1500,
  [ApiError(409, "ตั๋วเหลือไม่พอ")] SoldOut = 1501,
  [ApiError(404, "ไม่พบตั๋วนี้ในระบบ")] TicketNotFound = 1502,
  [ApiError(409, "ตั๋วนี้ถูกใช้หรือไม่พร้อมใช้งาน")] NotAdmissible = 1503,
  [ApiError(422, "ขณะนี้ปิดการขายตั๋ว")] SalesPaused = 1504,
  [ApiError(409, "สถานะคำสั่งซื้อไม่ถูกต้อง")] InvalidState = 1505
}
