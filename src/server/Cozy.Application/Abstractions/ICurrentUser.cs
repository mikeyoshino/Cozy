namespace Cozy.Application.Abstractions;

/// <summary>The authenticated caller, resolved from the JWT claims.</summary>
public interface ICurrentUser
{
  Guid UserId { get; }

  string Role { get; }

  bool IsAuthenticated { get; }
}
