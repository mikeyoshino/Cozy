namespace Cozy.Contracts.Features.Feed;

public enum FeedErrorCode
{
  [ApiError(422, "A post must contain text or media.")] PostEmpty = 1400,
  [ApiError(404, "Post not found.")] PostNotFound = 1401
}
