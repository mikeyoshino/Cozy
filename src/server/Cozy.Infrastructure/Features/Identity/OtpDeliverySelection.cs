namespace Cozy.Infrastructure.Features.Identity;

using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Identity;

public static class OtpDeliverySelection
{
  public static IOtpDelivery Create(string environmentName, string? provider)
  {
    if (string.Equals(provider, "DevelopmentMock", StringComparison.OrdinalIgnoreCase))
    {
      if (!string.Equals(environmentName, "Development", StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("Authentication:Otp:Provider=DevelopmentMock is only valid in Development.");
      return new DevelopmentOtpDelivery();
    }
    if (!string.IsNullOrWhiteSpace(provider) && !string.Equals(provider, "Unavailable", StringComparison.OrdinalIgnoreCase))
      throw new InvalidOperationException("Authentication:Otp:Provider is not a supported SMS provider.");
    return new UnavailableOtpDelivery();
  }
}

internal sealed class DevelopmentOtpDelivery : IOtpDelivery
{
  public bool IsAvailable => true;
  public bool IsDevelopmentMock => true;
  public Task<Result<bool>> SendAsync(string phoneNumber, string code, CancellationToken ct) =>
    Task.FromResult<Result<bool>>(true);
}

internal sealed class UnavailableOtpDelivery : IOtpDelivery
{
  public bool IsAvailable => false;
  public bool IsDevelopmentMock => false;
  public Task<Result<bool>> SendAsync(string phoneNumber, string code, CancellationToken ct) =>
    Task.FromResult<Result<bool>>(ApiError.From(IdentityErrorCode.DeliveryUnavailable));
}
