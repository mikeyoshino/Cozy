namespace Cozy.Architecture.Tests;

using Cozy.Contracts.Common;
using Cozy.Domain.Features.Venues;
using Cozy.Infrastructure.Persistence;
using Xunit;

/// <summary>
/// Layer direction is enforced by project references; these assertions keep it that way.
/// Domain -> nothing, Contracts -> nothing (except MediatR/FluentValidation),
/// Application -> Domain + Contracts, Infrastructure -> Application, Api -> everything.
/// </summary>
public sealed class LayerDependencyTests
{
  private static List<string?> References(Type type) =>
    type.Assembly.GetReferencedAssemblies().Select(reference => reference.Name).ToList();

  [Fact]
  public void Contracts_is_standalone()
  {
    var references = References(typeof(Result<>));

    Assert.DoesNotContain("Cozy.Domain", references);
    Assert.DoesNotContain("Cozy.Application", references);
    Assert.DoesNotContain("Cozy.Infrastructure", references);
    Assert.DoesNotContain("Cozy.Api", references);
    Assert.DoesNotContain(references, name => name is not null && name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
    Assert.DoesNotContain(references, name => name is not null && name.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal));
    Assert.DoesNotContain("Npgsql", references);
  }

  [Fact]
  public void Domain_has_no_dependency_on_any_other_layer()
  {
    var references = References(typeof(Venue));

    Assert.DoesNotContain("Cozy.Contracts", references);
    Assert.DoesNotContain("Cozy.Application", references);
    Assert.DoesNotContain("Cozy.Infrastructure", references);
    Assert.DoesNotContain("Cozy.Api", references);
    Assert.DoesNotContain("Microsoft.EntityFrameworkCore", references);
  }

  [Fact]
  public void Application_does_not_depend_on_infrastructure_or_aspnet()
  {
    var references = References(typeof(Cozy.Application.DependencyInjection));

    Assert.DoesNotContain("Cozy.Infrastructure", references);
    Assert.DoesNotContain("Cozy.Api", references);
    Assert.DoesNotContain(references, name => name is not null && name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
    // EF Core is allowed here on purpose: handlers work against IAppDbContext (one surface)
    // instead of a repository per aggregate.
  }

  [Fact]
  public void Infrastructure_does_not_depend_on_the_api()
  {
    var references = References(typeof(CozyDbContext));

    Assert.DoesNotContain("Cozy.Api", references);
    Assert.DoesNotContain(references, name => name is not null && name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
  }
}
