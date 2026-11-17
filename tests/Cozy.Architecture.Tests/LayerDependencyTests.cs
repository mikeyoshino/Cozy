namespace Cozy.Architecture.Tests;

using Cozy.Platform.Http;
using Xunit;

/// <summary>
/// The contracts assembly is shipped to the mobile apps. It must not drag the server stack in.
/// </summary>
public sealed class LayerDependencyTests
{
  [Fact]
  public void Contracts_does_not_reference_aspnet_core_or_ef_core()
  {
    var references = typeof(Result<>).Assembly
      .GetReferencedAssemblies()
      .Select(reference => reference.Name)
      .ToList();

    Assert.DoesNotContain(references, name => name is not null && name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
    Assert.DoesNotContain(references, name => name is not null && name.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal));
    Assert.DoesNotContain("Npgsql", references);
  }

  [Fact]
  public void Contracts_does_not_reference_the_api_project()
  {
    var references = typeof(Result<>).Assembly
      .GetReferencedAssemblies()
      .Select(reference => reference.Name)
      .ToList();

    Assert.DoesNotContain("Cozy.Server", references);
  }
}
