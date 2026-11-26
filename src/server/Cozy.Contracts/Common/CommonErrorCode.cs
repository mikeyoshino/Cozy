namespace Cozy.Contracts.Common;

/// <summary>Codes shared by every feature (1xx / 5xx). Feature-specific codes live in their slice.</summary>
public enum CommonErrorCode
{
  [ApiError(400, "The request is invalid.")] ValidationFailed = 100,
  [ApiError(401, "Please sign in.")] Unauthorized = 101,
  [ApiError(403, "You do not have permission to access this resource.")] Forbidden = 102,
  [ApiError(404, "The requested resource was not found.")] NotFound = 103,
  [ApiError(409, "The request conflicts with the current state.")] Conflict = 104,
  [ApiError(429, "Too many attempts. Please try again in a minute.")] TooManyRequests = 105,
  [ApiError(500, "An internal error occurred.")] Unexpected = 500
}
