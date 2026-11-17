namespace Cozy.Platform.Kernel;

/// <summary>A business rule was violated. Mapped to 409 by the API exception handler.</summary>
public sealed class DomainException(string code, string message) : Exception(message)
{
  public string Code { get; } = code;
}
