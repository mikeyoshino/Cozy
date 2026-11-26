namespace Cozy.Application.Features.Feed;

public sealed class FeedException(string message, int status = 400) : Exception(message)
{
  public ApiError Error { get; } = new(4200 + status, message, status);
}
public interface IFeedCursorProtector { string Protect(string value); string Unprotect(string value); }
