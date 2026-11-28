namespace Cozy.Contracts.Common;

using System.Reflection;

/// <summary>
/// A business error carried in the response envelope. <see cref="Code"/> is the int value of the
/// feature's error enum so the mobile app can switch on it without parsing messages.
/// </summary>
public sealed record ApiError(int Code, string Message, int Status)
{
  [System.Text.Json.Serialization.JsonIgnore]
  public long? RetryAfterSeconds { get; init; }

  public static ApiError From(Enum code)
  {
    var field = code.GetType().GetField(code.ToString());
    var attribute = field?.GetCustomAttribute<ApiErrorAttribute>();

    return new ApiError(
      Convert.ToInt32(code, System.Globalization.CultureInfo.InvariantCulture),
      attribute?.Message ?? code.ToString(),
      attribute?.Status ?? 400);
  }

  public static ApiError From(Enum code, string message) => From(code) with { Message = message };
}
