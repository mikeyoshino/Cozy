namespace Cozy.Application.Common.Behaviors;

using FluentValidation;

/// <summary>
/// Runs every registered <see cref="IValidator{T}"/> for the request before the handler.
/// Validation failures are exceptional (400), business failures are returned as
/// <see cref="Http.ApiProblem"/> by the handler itself.
/// </summary>
public sealed class ValidationBehavior<TRequest, TResponse>(IEnumerable<IValidator<TRequest>> validators)
  : IPipelineBehavior<TRequest, TResponse>
  where TRequest : notnull
{
  public async Task<TResponse> Handle(
    TRequest request,
    RequestHandlerDelegate<TResponse> next,
    CancellationToken cancellationToken)
  {
    var validatorList = validators.ToList();
    if (validatorList.Count == 0)
    {
      return await next();
    }

    var context = new ValidationContext<TRequest>(request);
    var results = await Task.WhenAll(validatorList.Select(validator => validator.ValidateAsync(context, cancellationToken)));
    var failures = results.SelectMany(result => result.Errors).Where(failure => failure is not null).ToList();

    if (failures.Count > 0)
    {
      throw new CozyValidationException(failures);
    }

    return await next();
  }
}
