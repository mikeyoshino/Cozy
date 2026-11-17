namespace Cozy.Features.Venues;

using Cozy.Platform.Http;

public enum VenuesErrorCode
{
  [ApiError(404, "ไม่พบร้านที่ระบุ")] VenueNotFound = 1100,
  [ApiError(422, "ร้านต้องมีอย่างน้อยหนึ่งแนวเพลง")] GenreRequired = 1101,
  [ApiError(403, "เฉพาะเจ้าของร้านเท่านั้น")] NotOwner = 1102
}
