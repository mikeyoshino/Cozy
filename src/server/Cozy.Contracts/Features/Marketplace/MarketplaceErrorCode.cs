namespace Cozy.Features.Marketplace;

using Cozy.Platform.Http;

public enum MarketplaceErrorCode
{
  [ApiError(404, "ไม่พบประกาศขายนี้")] ListingNotFound = 1600,
  [ApiError(422, "ราคาขายต่อห้ามเกินราคาหน้าตั๋ว")] PriceAboveFaceValue = 1601,
  [ApiError(409, "ประกาศนี้ไม่พร้อมขายแล้ว")] ListingNotAvailable = 1602,
  [ApiError(422, "ซื้อประกาศของตัวเองไม่ได้")] SelfPurchase = 1603,
  [ApiError(409, "ตั๋วนี้ยังลงขายไม่ได้")] TicketNotListable = 1604,
  [ApiError(409, "สถานะประกาศไม่ถูกต้อง")] InvalidState = 1605
}
