namespace Cozy.Architecture.Tests;

using Cozy.Features.Venues;
using Cozy.Platform.Http;
using Xunit;

/// <summary>Layer direction is enforced by project references; these assertions keep it that way.</summary>
public sealed class LayerDependencyTests
{
  [Fact]
  public void Domain_has_no_infrastructure_or_contracts_dependency()
  {
    var references = typeof(Venue).Assembly.GetReferencedAssemblies().Select(reference => reference.Name).ToList();

    Assert.DoesNotContain("Microsoft.EntityFrameworkCore", references);
    Assert.DoesNotContain("Cozy.Contracts", references);
    Assert.DoesNotContain("Cozy.Application", references);
    Assert.DoesNotContain("Cozy.Infrastructure", references);
  }

  [Fact]
  public void Contracts_does_not_depend_on_the_domain()
  {
    var references = typeof(Result<>).Assembly.GetReferencedAssemblies().Select(reference => reference.Name).ToList();

    Assert.DoesNotContain("Cozy.Domain", references);
    Assert.DoesNotContain("Microsoft.AspNetCore", references);
  }

  [Fact]
  public void Api_problem_carries_no_aspnet_dependency()
  {
    var references = typeof(ApiProblem).Assembly.GetReferencedAssemblies().Select(reference => reference.Name).ToList();

    Assert.DoesNotContain(references, name => name is not null && name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
  }
}
