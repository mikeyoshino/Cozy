namespace Cozy.Platform.Http;

public static class ResultExtensions
{
  public static IResult ToHttpResult<T>(this Result<T> result)
    => result.IsSuccess ? Results.Ok(result.Value) : result.Problem!.ToProblemResult();

  public static IResult ToProblemResult(this ApiProblem problem)
    => Results.Problem(
      statusCode: problem.Status,
      title: problem.Code,
      detail: problem.Message,
      extensions: new Dictionary<string, object?> { ["code"] = problem.Code });
}
