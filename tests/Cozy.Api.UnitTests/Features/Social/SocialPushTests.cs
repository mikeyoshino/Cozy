namespace Cozy.Api.UnitTests.Features.Social;

using Microsoft.Extensions.Configuration;
using Xunit;

public sealed class SocialPushTests
{
  [Fact]
  public void Missing_provider_credentials_are_explicitly_unconfigured_not_success()
  {
    var type = typeof(Cozy.Infrastructure.DependencyInjection).Assembly.GetType("Cozy.Infrastructure.Features.Push.PushConfiguration");
    Assert.NotNull(type);
    var config = new ConfigurationBuilder().Build();
    var capability = type.GetMethod("Capability")!.Invoke(null, [config])!;
    Assert.False((bool)capability.GetType().GetProperty("FcmConfigured")!.GetValue(capability)!);
    Assert.False((bool)capability.GetType().GetProperty("ApnsConfigured")!.GetValue(capability)!);
    Assert.Equal("Unconfigured", capability.GetType().GetProperty("State")!.GetValue(capability));
  }
}
