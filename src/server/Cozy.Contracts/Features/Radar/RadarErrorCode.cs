namespace Cozy.Contracts.Features.Radar;


public enum RadarErrorCode
{
  [ApiError(422, "The search radius is invalid.")] InvalidScope = 1300
}
