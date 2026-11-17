namespace Cozy.Application.Common;

/// <summary>Declares the HTTP status and the default (Thai) message of a business error code.</summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class ApiErrorAttribute(int status, string message) : Attribute
{
  public int Status { get; } = status;

  public string Message { get; } = message;
}
