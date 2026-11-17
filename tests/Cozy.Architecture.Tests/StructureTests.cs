namespace Cozy.Architecture.Tests;

using Xunit;

/// <summary>
/// Structural guards for the two-project layout: contracts are shared with the mobile apps, the
/// implementation lives in the API project, and every use case has both halves.
/// </summary>
public sealed class StructureTests
{
  [Fact]
  public void Every_handler_has_a_matching_contract_folder()
  {
    var serverFeatures = Path.Combine(RepositoryRoot.Path, "src", "server", "Cozy.Server", "Features");
    var contractFeatures = Path.Combine(RepositoryRoot.Path, "src", "server", "Cozy.Contracts", "Features");

    var missing = Directory
      .EnumerateFiles(serverFeatures, "*Handler.cs", SearchOption.AllDirectories)
      .Select(handler => Path.GetRelativePath(serverFeatures, Path.GetDirectoryName(handler)!))
      .Where(relativeUseCasePath => !Directory.Exists(Path.Combine(contractFeatures, relativeUseCasePath)))
      .ToList();

    Assert.True(
      missing.Count == 0,
      "Use cases with a handler but no contract folder:" + Environment.NewLine + string.Join(Environment.NewLine, missing));
  }

  [Fact]
  public void Every_use_case_has_exactly_one_endpoint()
  {
    var serverFeatures = Path.Combine(RepositoryRoot.Path, "src", "server", "Cozy.Server", "Features");

    var duplicates = Directory
      .EnumerateDirectories(serverFeatures, "*", SearchOption.AllDirectories)
      .Where(directory => Directory.EnumerateFiles(directory, "*Handler.cs").Any())
      .Where(directory => Directory.EnumerateFiles(directory, "*Endpoint.cs").Count() != 1)
      .Select(directory => Path.GetRelativePath(serverFeatures, directory))
      .ToList();

    Assert.True(
      duplicates.Count == 0,
      "Use-case folders without exactly one endpoint:" + Environment.NewLine + string.Join(Environment.NewLine, duplicates));
  }

  [Fact]
  public void Handlers_do_not_depend_on_http_types()
  {
    var serverFeatures = Path.Combine(RepositoryRoot.Path, "src", "server", "Cozy.Server", "Features");

    var offenders = Directory
      .EnumerateFiles(serverFeatures, "*Handler.cs", SearchOption.AllDirectories)
      .Where(file => File.ReadAllText(file).Contains("Microsoft.AspNetCore", StringComparison.Ordinal))
      .Select(file => Path.GetRelativePath(RepositoryRoot.Path, file))
      .ToList();

    Assert.True(
      offenders.Count == 0,
      "Handlers must stay callable outside HTTP (no Microsoft.AspNetCore):" + Environment.NewLine + string.Join(Environment.NewLine, offenders));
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
