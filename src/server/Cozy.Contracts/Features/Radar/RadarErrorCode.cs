namespace Cozy.Features.Radar;

using Cozy.Platform.Http;

public enum RadarErrorCode
{
  [ApiError(422, "รัศมีค้นหาไม่ถูกต้อง")] InvalidScope = 1300
}
