namespace Cozy.Api.UnitTests.Features.Identity;

using Cozy.Application.Abstractions;
using Cozy.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public sealed class AuthDependencyInjectionTests
{
  [Fact]
  public void Shared_infrastructure_does_not_require_customer_tokens_or_sms_in_the_club_host()
  {
    var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      ["ConnectionStrings:Cozy"] = "Host=localhost;Port=5433;Database=cozy_auth_design_only;Username=cozy;Password=cozy"
    }).Build();
    var services = new ServiceCollection().AddInfrastructure(configuration);
    Assert.DoesNotContain(services, service => service.ServiceType == typeof(IEmailAuthService) || service.ServiceType == typeof(IOtpAuthService));
  }
}
