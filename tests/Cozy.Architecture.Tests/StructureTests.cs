namespace Cozy.Architecture.Tests;

using Xunit;

/// <summary>
/// Feature-based layout guards: every layer keeps the same <c>Features/&lt;Slice&gt;/&lt;UseCase&gt;</c>
/// path, every handler has its contract, every use case is reachable from a controller.
/// </summary>
public sealed class StructureTests
{
  private static string ApplicationFeatures => Path.Combine(RepositoryRoot.Path, "src", "server", "Cozy.Application", "Features");
  private static string ContractFeatures => Path.Combine(RepositoryRoot.Path, "src", "server", "Cozy.Contracts", "Features");
  private static string ApiFeatures => Path.Combine(RepositoryRoot.Path, "src", "server", "Cozy.Api", "Features");

  [Fact]
  public void Every_handler_has_a_contract_with_the_same_feature_path()
  {
    var missing = Directory
      .EnumerateFiles(ApplicationFeatures, "*Handler.cs", SearchOption.AllDirectories)
      .Where(handler =>
      {
        var relative = Path.GetRelativePath(ApplicationFeatures, Path.GetDirectoryName(handler)!);
        var contractFolder = Path.Combine(ContractFeatures, relative);

        return !Directory.Exists(contractFolder)
               || (!Directory.EnumerateFiles(contractFolder, "*Command.cs").Any()
                   && !Directory.EnumerateFiles(contractFolder, "*Query.cs").Any());
      })
      .Select(handler => Path.GetRelativePath(ApplicationFeatures, handler))
      .ToList();

    Assert.True(
      missing.Count == 0,
      "Handlers without a matching contract folder:" + Environment.NewLine + string.Join(Environment.NewLine, missing));
  }

  [Fact]
  public void Handler_folders_exist_in_the_same_shape_as_contract_folders()
  {
    var contractUseCases = Directory
      .EnumerateDirectories(ContractFeatures, "*", SearchOption.AllDirectories)
      .Where(directory => Directory.EnumerateFiles(directory, "*Command.cs").Any()
                         || Directory.EnumerateFiles(directory, "*Query.cs").Any())
      .Select(directory => Path.GetRelativePath(ContractFeatures, directory))
      .Order()
      .ToList();

    var handlerUseCases = Directory
      .EnumerateFiles(ApplicationFeatures, "*Handler.cs", SearchOption.AllDirectories)
      .Select(file => Path.GetRelativePath(ApplicationFeatures, Path.GetDirectoryName(file)!))
      .Order()
      .ToList();

    Assert.Equal(contractUseCases, handlerUseCases);
  }

  [Fact]
  public void Handlers_do_not_depend_on_http_types()
  {
    var offenders = Directory
      .EnumerateFiles(ApplicationFeatures, "*Handler.cs", SearchOption.AllDirectories)
      .Where(file => File.ReadAllText(file).Contains("Microsoft.AspNetCore", StringComparison.Ordinal))
      .Select(file => Path.GetRelativePath(ApplicationFeatures, file))
      .ToList();

    Assert.True(
      offenders.Count == 0,
      "Handlers must stay callable outside HTTP:" + Environment.NewLine + string.Join(Environment.NewLine, offenders));
  }

  [Fact]
  public void Controllers_are_thin()
  {
    var overweight = Directory
      .EnumerateFiles(ApiFeatures, "*Controller.cs", SearchOption.AllDirectories)
      .Where(file => File.ReadAllText(file).Contains("DbContext", StringComparison.Ordinal)
                     || File.ReadAllText(file).Contains("IRepository", StringComparison.Ordinal))
      .Select(file => Path.GetFileName(file))
      .ToList();

    Assert.True(
      overweight.Count == 0,
      "Controllers must not touch persistence:" + Environment.NewLine + string.Join(Environment.NewLine, overweight));
  }

  [Fact]
  public void Every_controller_action_declares_its_endpoint_name()
  {
    var offenders = new List<string>();

    foreach (var file in Directory.EnumerateFiles(ApiFeatures, "*Controller.cs", SearchOption.AllDirectories))
    {
      var text = File.ReadAllText(file);
      var actions = System.Text.RegularExpressions.Regex.Matches(text, @"\[Http(Get|Post|Put|Delete|Patch)").Count;
      var names = System.Text.RegularExpressions.Regex.Matches(text, @"\[EndpointName\(").Count;

      if (actions != names)
      {
        offenders.Add($"{Path.GetFileName(file)}: {actions} actions, {names} endpoint names");
      }
    }

    Assert.True(
      offenders.Count == 0,
      "Each action must set [EndpointName(<RouteName>)] so the contract names the operation:" +
      Environment.NewLine + string.Join(Environment.NewLine, offenders));
  }

  [Fact]
  public void Every_use_case_is_registered_by_a_controller()
  {
    var controllers = string.Concat(
      Directory.EnumerateFiles(ApiFeatures, "*Controller.cs", SearchOption.AllDirectories).Select(File.ReadAllText));

    var unregistered = Directory
      .EnumerateFiles(ContractFeatures, "*Command.cs", SearchOption.AllDirectories)
      .Concat(Directory.EnumerateFiles(ContractFeatures, "*Query.cs", SearchOption.AllDirectories))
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
