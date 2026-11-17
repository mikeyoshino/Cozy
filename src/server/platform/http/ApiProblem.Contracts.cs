namespace Cozy.Platform.Http;

/// <summary>
/// Transport-neutral error contract. It lives in the contracts assembly (and carries no ASP.NET
/// dependency) so the MAUI client can deserialize the same shape the API produces.
/// </summary>
public sealed record ApiProblem(string Code, string Message, int Status)
{
  public static ApiProblem Validation(string message) => new("validation_error", message, 400);
  public static ApiProblem Unauthorized(string message) => new("unauthorized", message, 401);
  public static ApiProblem Forbidden(string message) => new("forbidden", message, 403);
  public static ApiProblem NotFound(string code, string message) => new(code, message, 404);
  public static ApiProblem Conflict(string code, string message) => new(code, message, 409);
  public static ApiProblem Unprocessable(string code, string message) => new(code, message, 422);
}
