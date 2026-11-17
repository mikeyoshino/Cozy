namespace Cozy.Architecture.Tests;

using System.Text.RegularExpressions;
using Xunit;

/// <summary>
/// Keeps namespace = folder: a file under <c>src/server/&lt;Project&gt;/a/b/</c> must declare
/// <c>&lt;Project&gt;.a.b</c>. The EF migration scaffolder defaults to
/// <c>Cozy.Persistence.Migrations</c> for files in <c>Cozy.Infrastructure/Persistence/Migrations</c>,
/// which compiles and passes every other test — this guard is the only thing that catches it.
/// Files with no namespace declaration (top-level <c>Program.cs</c>, <c>GlobalUsings.cs</c>) are skipped.
/// </summary>
public sealed class NamespaceConventionTests
{
  private static readonly Regex NamespaceDeclaration = new(
    @"^[ \t]*namespace\s+(?<name>[A-Za-z_][A-Za-z0-9_.]*)\s*[;{]",
    RegexOptions.Multiline);

  [Fact]
  public void Every_server_file_declares_the_namespace_of_its_folder()
  {
    var serverRoot = Path.Combine(RepositoryRoot.Path, "src", "server");

    var files = Directory
      .EnumerateFiles(serverRoot, "*.cs", SearchOption.AllDirectories)
      .Where(file => !IsUnderBuildOutput(serverRoot, file))
      .Order()
      .ToList();

    Assert.NotEmpty(files);

    var mismatches = new List<string>();

    foreach (var file in files)
    {
      var match = NamespaceDeclaration.Match(File.ReadAllText(file));
      if (!match.Success)
      {
        continue;
      }

      var relative = Path.GetRelativePath(serverRoot, file);
      var expected = ExpectedNamespace(relative);
      var actual = match.Groups["name"].Value;

      if (!string.Equals(actual, expected, StringComparison.Ordinal))
      {
        mismatches.Add($"{relative}: declared '{actual}', expected '{expected}'");
      }
    }

    Assert.True(
      mismatches.Count == 0,
      "Namespace must match the folder name:" + Environment.NewLine + string.Join(Environment.NewLine, mismatches));
  }

  private static bool IsUnderBuildOutput(string serverRoot, string file)
  {
    var relative = Path.GetRelativePath(serverRoot, file);
    var segments = relative.Split(Path.DirectorySeparatorChar);

    return segments.Contains("bin") || segments.Contains("obj");
  }

  /// <summary>
  /// <c>src/server/&lt;Project&gt;/a/b/C.cs</c> => <c>&lt;Project&gt;.a.b</c>.
  /// The project folder already carries the full namespace root (<c>Cozy.Infrastructure</c>).
  /// </summary>
  private static string ExpectedNamespace(string relativePath)
  {
    var segments = relativePath.Split(Path.DirectorySeparatorChar);
    var project = segments[0];
    var folders = segments.Skip(1).Take(segments.Length - 2);

    return string.Join('.', folders.Prepend(project));
  }
}
