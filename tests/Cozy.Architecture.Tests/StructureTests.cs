namespace Cozy.Architecture.Tests;

using Xunit;

/// <summary>
/// Guards for the layered layout: every handler has its contract, every contract is reachable
/// from a controller, handlers stay callable outside HTTP, controllers stay thin.
/// </summary>
public sealed class StructureTests
{
  private static string Application => Path.Combine(RepositoryRoot.Path, "src", "server", "Cozy.Application");
  private static string Contracts => Path.Combine(RepositoryRoot.Path, "src", "server", "Cozy.Contracts");
  private static string Api => Path.Combine(RepositoryRoot.Path, "src", "server", "Cozy.Api");

  [Fact]
  public void Every_handler_has_a_contract_in_the_contracts_project()
  {
    var missing = Directory
      .EnumerateFiles(Application, "*Handler.cs", SearchOption.AllDirectories)
      .Where(handler =>
      {
        var relative = Path.GetRelativePath(Application, Path.GetDirectoryName(handler)!);
        var contractFolder = Path.Combine(Contracts, "Features", relative);

        return !Directory.Exists(contractFolder)
               || (!Directory.EnumerateFiles(contractFolder, "*Command.cs").Any()
                   && !Directory.EnumerateFiles(contractFolder, "*Query.cs").Any());
      })
      .Select(handler => Path.GetRelativePath(Application, handler))
      .ToList();

    Assert.True(
      missing.Count == 0,
      "Handlers without a Command/Query in Cozy.Contracts:" + Environment.NewLine + string.Join(Environment.NewLine, missing));
  }

  [Fact]
  public void Handlers_do_not_depend_on_http_types()
  {
    var offenders = Directory
      .EnumerateFiles(Application, "*Handler.cs", SearchOption.AllDirectories)
      .Where(file => File.ReadAllText(file).Contains("Microsoft.AspNetCore", StringComparison.Ordinal))
      .Select(file => Path.GetRelativePath(Application, file))
      .ToList();

    Assert.True(
      offenders.Count == 0,
      "Handlers must stay callable outside HTTP:" + Environment.NewLine + string.Join(Environment.NewLine, offenders));
  }

  [Fact]
  public void Controllers_are_thin()
  {
    var overweight = Directory
      .EnumerateFiles(Path.Combine(Api, "Controllers"), "*Controller.cs")
      .Where(file => File.ReadAllText(file).Contains("DbContext", StringComparison.Ordinal))
      .Select(file => Path.GetFileName(file))
      .ToList();

    Assert.True(
      overweight.Count == 0,
      "Controllers must not touch persistence:" + Environment.NewLine + string.Join(Environment.NewLine, overweight));
  }

  [Fact]
  public void Every_use_case_is_registered_by_a_controller()
  {
    var controllers = string.Concat(
      Directory.EnumerateFiles(Path.Combine(Api, "Controllers"), "*Controller.cs").Select(File.ReadAllText));

    var unregistered = Directory
      .EnumerateFiles(Contracts, "*Command.cs", SearchOption.AllDirectories)
      .Concat(Directory.EnumerateFiles(Contracts, "*Query.cs", SearchOption.AllDirectories))
      .Select(file => Path.GetFileNameWithoutExtension(file))
      .Where(name => !controllers.Contains(name, StringComparison.Ordinal))
      .ToList();

    Assert.True(
      unregistered.Count == 0,
      "Use cases with no controller action:" + Environment.NewLine + string.Join(Environment.NewLine, unregistered));
  }
}

internal static class RepositoryRoot
{
  public static string Path { get; } = Find();

  private static string Find()
  {
    var directory = new DirectoryInfo(AppContext.BaseDirectory);

    while (directory is not null && !File.Exists(System.IO.Path.Combine(directory.FullName, "Cozy.sln")))
    {
      directory = directory.Parent;
    }

    return directory?.FullName ?? throw new InvalidOperationException("Cozy.sln not found above the test output directory");
  }
}
