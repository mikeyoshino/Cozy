namespace Cozy.Architecture.Tests;

using Xunit;

/// <summary>
/// Guards for the four-project layout: each use case has a request, a handler and a controller
/// action, and handlers stay callable outside HTTP.
/// </summary>
public sealed class StructureTests
{
  private static string Application => Path.Combine(RepositoryRoot.Path, "src", "server", "Cozy.Application");
  private static string Api => Path.Combine(RepositoryRoot.Path, "src", "server", "Cozy.Api");

  [Fact]
  public void Every_handler_has_a_request_or_command_in_the_same_folder()
  {
    var missing = Directory
      .EnumerateFiles(Application, "*Handler.cs", SearchOption.AllDirectories)
      .Where(handler =>
      {
        var folder = Path.GetDirectoryName(handler)!;
        return !Directory.EnumerateFiles(folder, "*Command.cs").Any()
               && !Directory.EnumerateFiles(folder, "*Query.cs").Any();
      })
      .Select(handler => Path.GetRelativePath(Application, handler))
      .ToList();

    Assert.True(
      missing.Count == 0,
      "Handlers without a Command/Query beside them:" + Environment.NewLine + string.Join(Environment.NewLine, missing));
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
  public void Every_use_case_route_is_registered_by_a_controller()
  {
    var controllers = string.Concat(
      Directory.EnumerateFiles(Path.Combine(Api, "Controllers"), "*Controller.cs").Select(File.ReadAllText));

    var unregistered = Directory
      .EnumerateFiles(Application, "*Command.cs", SearchOption.AllDirectories)
      .Concat(Directory.EnumerateFiles(Application, "*Query.cs", SearchOption.AllDirectories))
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
