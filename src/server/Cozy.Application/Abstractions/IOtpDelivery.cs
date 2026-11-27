namespace Cozy.Application.Abstractions;

public interface IOtpDelivery
{
  bool IsAvailable { get; }
  bool IsDevelopmentMock { get; }
  Task<Result<bool>> SendAsync(string phoneNumber, string code, CancellationToken cancellationToken);
}
