namespace Cozy.Club.Web;

using System.Net;

public sealed class ClubApiException(HttpStatusCode statusCode, string message,
  IDictionary<string, string[]>? fieldErrors = null) : Exception(message)
{
  public IDictionary<string, string[]> FieldErrors { get; } = fieldErrors ?? new Dictionary<string, string[]>();
  public HttpStatusCode StatusCode { get; } = statusCode;
}
