namespace Cozy.Features.Feed;

using Cozy.Platform.Http;

public enum FeedErrorCode
{
  [ApiError(422, "โพสต์ต้องมีข้อความหรือสื่อ")] PostEmpty = 1400,
  [ApiError(404, "ไม่พบโพสต์นี้")] PostNotFound = 1401
}
