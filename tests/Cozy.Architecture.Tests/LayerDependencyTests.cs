namespace Cozy.Architecture.Tests;

using Cozy.Application.Common;
using Cozy.Domain.Venues;
using Cozy.Infrastructure.Persistence;
using Xunit;

/// <summary>Layer direction is enforced by project references; these assertions keep it that way.</summary>
public sealed class LayerDependencyTests
{
  [Fact]
  public void Domain_has_no_dependency_on_any_other_layer()
  {
    var references = typeof(Venue).Assembly.GetReferencedAssemblies().Select(reference => reference.Name).ToList();

    Assert.DoesNotContain("Cozy.Application", references);
    Assert.DoesNotContain("Cozy.Infrastructure", references);
    Assert.DoesNotContain("Cozy.Api", references);
    Assert.DoesNotContain("Microsoft.EntityFrameworkCore", references);
  }

  [Fact]
  public void Application_does_not_depend_on_infrastructure_or_aspnet()
  {
    var references = typeof(Result<>).Assembly.GetReferencedAssemblies().Select(reference => reference.Name).ToList();

    Assert.DoesNotContain("Cozy.Infrastructure", references);
    Assert.DoesNotContain("Cozy.Api", references);
    Assert.DoesNotContain(references, name => name is not null && name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
    Assert.DoesNotContain(references, name => name is not null && name.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal));
  }

  [Fact]
  public void Infrastructure_does_not_depend_on_the_api()
  {
    var references = typeof(CozyDbContext).Assembly.GetReferencedAssemblies().Select(reference => reference.Name).ToList();

    Assert.DoesNotContain("Cozy.Api", references);
    Assert.DoesNotContain(references, name => name is not null && name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
  }
}
