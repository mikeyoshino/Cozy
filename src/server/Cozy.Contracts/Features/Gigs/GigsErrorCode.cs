namespace Cozy.Features.Gigs;

using Cozy.Platform.Http;

public enum GigsErrorCode
{
  [ApiError(404, "ไม่พบตารางงานนี้")] GigNotFound = 1200,
  [ApiError(422, "เวลาเริ่มและเวลาจบต้องไม่เท่ากัน")] InvalidTime = 1201,
  [ApiError(422, "ตารางงานต้องมีศิลปินอย่างน้อยหนึ่งคน")] LineupRequired = 1202,
  [ApiError(403, "เฉพาะเจ้าของร้านเท่านั้นที่จัดการตารางงานได้")] NotVenueOwner = 1203
}
