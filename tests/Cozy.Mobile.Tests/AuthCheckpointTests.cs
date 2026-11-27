namespace Cozy.Mobile.Tests;

using Cozy.Mobile.Core.Api;
using Xunit;

public sealed class AuthCheckpointTests
{
  [Theory]
  [InlineData("LoginEmailAsync")]
  [InlineData("RegisterEmailAsync")]
  [InlineData("RequestOtpAsync")]
  public void Typed_client_exposes_customer_authentication(string method) =>
    Assert.NotNull(typeof(ICozyApi).GetMethod(method));
}
