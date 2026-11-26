namespace Cozy.Application.Features.Promotions;

public sealed class CommerceException(string message, int status = 409, string? field = null, int? code = null) : Exception(message)
{
  public ApiError Error { get; } = new(code ?? 8000 + status, message, status);
  public IDictionary<string, string[]>? Fields { get; } = field is null ? null : new Dictionary<string, string[]> { [field] = [message] };
}
