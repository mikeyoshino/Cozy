namespace Cozy.Api.UnitTests.Features.Identity;

using Cozy.Infrastructure.Features.Identity;
using Xunit;

public sealed class OtpDeliveryTests
{
  [Theory]
  [InlineData("Development")]
  [InlineData("Production")]
  [InlineData("Staging")]
  public void Mock_requires_explicit_configuration(string environment)
  {
    var delivery = OtpDeliverySelection.Create(environment, null);
    Assert.False(delivery.IsAvailable);
    Assert.False(delivery.IsDevelopmentMock);
  }

  [Theory]
  [InlineData("Production")]
  [InlineData("Staging")]
  public void Production_mock_configuration_fails_validation(string environment) =>
    Assert.Throws<InvalidOperationException>(() => OtpDeliverySelection.Create(environment, "DevelopmentMock"));

  [Fact]
  public void Only_explicit_development_provider_is_a_mock()
  {
    var delivery = OtpDeliverySelection.Create("Development", "DevelopmentMock");
    Assert.True(delivery.IsAvailable);
    Assert.True(delivery.IsDevelopmentMock);
  }
}
