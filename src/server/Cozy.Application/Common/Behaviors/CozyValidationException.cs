namespace Cozy.Application.Common.Behaviors;

using FluentValidation.Results;

/// <summary>Thrown by <see cref="ValidationBehavior{TRequest,TResponse}"/> and mapped to a 400.</summary>
public sealed class CozyValidationException(IEnumerable<ValidationFailure> failures)
  : Exception("One or more validation errors occurred.")
{
  public IReadOnlyList<ValidationFailure> Errors { get; } = failures.ToList();

  public IDictionary<string, string[]> ToDictionary() =>
    Errors
      .GroupBy(failure => failure.PropertyName)
      .ToDictionary(group => group.Key, group => group.Select(failure => failure.ErrorMessage).ToArray());
}
