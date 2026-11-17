namespace Cozy.Application.Common;

using System.Text.Json.Serialization;

/// <summary>
/// Response envelope shared by every endpoint:
/// <c>{ "success": true, "data": { ... } }</c> on success and
/// <c>{ "success": false, "code": 1100, "message": "...", "data": null }</c> on failure.
/// <see cref="Code"/> is omitted when it is 0 (success).
/// </summary>
public abstract class BaseResponse
{
  [JsonPropertyOrder(0)]
  public bool Success { get; init; }

  [JsonPropertyOrder(1)]
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
  public int Code { get; init; }

  [JsonPropertyOrder(2)]
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
  public string? Message { get; init; }

  /// <summary>Field-level messages for validation failures only.</summary>
  [JsonPropertyOrder(3)]
  [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
  public IDictionary<string, string[]>? Errors { get; init; }
}
