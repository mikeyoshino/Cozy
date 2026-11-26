namespace Cozy.Contracts.Features.Media;

public sealed record CreateMediaUpload(string FileName, string ContentType, long Bytes);
public sealed record MediaUploadSession(Guid MediaId, string Method, string UploadUrl,
  IReadOnlyDictionary<string, string> RequiredHeaders, DateTimeOffset ExpiresAt);
public sealed record MediaStatusDetails(Guid MediaId, string Status, string? ErrorCode, bool Retryable, long Version);
public sealed record MediaJobDetails(Guid MediaId, Guid OwnerId, string Status, int Attempts,
  string? ErrorCode, DateTimeOffset CreatedAt, long Version);
public sealed record RetryMediaRequest(string Reason, long ExpectedVersion);
