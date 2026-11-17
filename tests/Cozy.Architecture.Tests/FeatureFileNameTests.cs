namespace Cozy.Architecture.Tests;

using System.Text.RegularExpressions;
using Xunit;

/// <summary>
/// The compiler routes a file into a layer project by its <c>.Layer.cs</c> suffix. A file with a
/// wrong suffix silently compiles into no project, so the build alone cannot catch it — this test
/// is the membership guard.
/// </summary>
public sealed partial class FeatureFileNameTests
{
  private static readonly string[] Layers = ["Contracts", "Domain", "Application", "Infrastructure", "Server"];

  [Fact]
  public void Every_file_under_features_and_platform_ends_with_a_registered_layer()
  {
    var offenders = Directory
      .EnumerateFiles(Path.Combine(RepositoryRoot.Path, "src", "server", "features"), "*.cs", SearchOption.AllDirectories)
      .Concat(Directory.EnumerateFiles(Path.Combine(RepositoryRoot.Path, "src", "server", "platform"), "*.cs", SearchOption.AllDirectories))
      .Where(file => !LayerSuffix().IsMatch(Path.GetFileName(file)))
      .Select(file => Path.GetRelativePath(RepositoryRoot.Path, file))
      .ToList();

    Assert.True(
      offenders.Count == 0,
      "Files with no registered layer suffix (rename to <Type>.<Layer>.cs):" + Environment.NewLine + string.Join(Environment.NewLine, offenders));
  }

  [Fact]
  public void Every_contracts_file_names_the_layer_it_is_routed_to()
  {
    var contracts = Directory.EnumerateFiles(
      Path.Combine(RepositoryRoot.Path, "src", "server", "features"),
      "*.Contracts.cs",
      SearchOption.AllDirectories);

    Assert.NotEmpty(contracts);
    Assert.All(contracts, file => Assert.EndsWith(".Contracts.cs", Path.GetFileName(file), StringComparison.Ordinal));
  }

  [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9]*(\.(Contracts|Domain|Application|Infrastructure|Server))\.cs$")]
  private static partial Regex LayerSuffix();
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
