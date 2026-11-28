namespace Cozy.Contracts.Features.Push;

public enum PushErrorCode
{
  [ApiError(503, "Push notifications are not configured.")] PushUnconfigured = 2100,
  [ApiError(409, "Device revision does not match the latest registration.")] DeviceRevisionConflict = 2101
}
