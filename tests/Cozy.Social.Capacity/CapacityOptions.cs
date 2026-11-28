namespace Cozy.Social.Capacity;

using System.Globalization;

public sealed record CapacityOptions(
  Uri[] Apis, string Scenario, int Connections, int MessagesPerSecond,
  TimeSpan Warmup, TimeSpan Duration, string OutputDirectory, bool Smoke,
  string TopologyFile, int ReadIntervalSeconds, bool SeedOnly = false)
{
  public static CapacityOptions Parse(string[] arguments, Func<string, string?> environment)
  {
    var values = new Dictionary<string, string>(StringComparer.Ordinal);
    var isolated = false;
    var smoke = false;
    var seedOnly = false;
    for (var index = 0; index < arguments.Length; index++)
    {
      var key = arguments[index];
      if (key == "--isolated") { isolated = true; continue; }
      if (key == "--smoke") { smoke = true; continue; }
      if (key == "--seed-only") { seedOnly = true; continue; }
      if (key is not ("--api" or "--scenario" or "--connections" or "--messages-per-second" or
          "--warmup-seconds" or "--duration-seconds" or "--output" or "--topology" or "--read-interval-seconds"))
        throw new ArgumentException($"Unknown capacity option: {key}");
      if (++index >= arguments.Length || !values.TryAdd(key, arguments[index]))
        throw new ArgumentException($"Missing or repeated capacity option: {key}");
    }
    if (!isolated || environment("COZY_SOCIAL_ISOLATED_TEST") != "1")
      throw new InvalidOperationException("Capacity traffic requires an explicitly isolated test deployment.");
    var apiValue = Value("--api", environment("COZY_SOCIAL_CAPACITY_API"));
    var allowed = (environment("COZY_SOCIAL_CAPACITY_ALLOWED_HOSTS") ?? "").Split(',', StringSplitOptions.TrimEntries);
    var apis = apiValue.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
      .Select(value => new Uri(value, UriKind.Absolute)).ToArray();
    if (apis.Length == 0 || apis.Any(uri => uri.Scheme is not ("http" or "https") ||
        (!uri.IsLoopback && !allowed.Contains(uri.Host, StringComparer.OrdinalIgnoreCase)) ||
        uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0 || uri.AbsolutePath != "/"))
      throw new ArgumentException("Capacity APIs must be loopback or explicitly allowed isolated hosts.");
    var scenario = Value("--scenario", "distributed");
    if (scenario is not ("distributed" or "hot-party" or "media"))
      throw new ArgumentException("Scenario must be distributed, hot-party or media.");
    var connections = Number("--connections", 10_000, 1, 100_000);
    var rate = Number("--messages-per-second", scenario == "distributed" ? 200 : scenario == "hot-party" ? 5 : 0, 0, 100_000);
    if (scenario != "media" && rate == 0)
      throw new ArgumentException("A text workload requires a positive message rate.");
    return new(apis, scenario, connections, rate,
      TimeSpan.FromSeconds(Number("--warmup-seconds", 600, 0, 86_400)),
      TimeSpan.FromSeconds(Number("--duration-seconds", 3600, 1, 86_400)),
      OwnedPath(Value("--output", Path.Combine("artifacts", "social-capacity", scenario))), smoke,
      Value("--topology", environment("COZY_SOCIAL_CAPACITY_TOPOLOGY")),
      Number("--read-interval-seconds", 30, 1, 3600), seedOnly);

    string Value(string key, string? fallback) =>
      values.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value :
      !string.IsNullOrWhiteSpace(fallback) ? fallback : throw new ArgumentException($"Required capacity option: {key}");
    int Number(string key, int fallback, int minimum, int maximum)
    {
      if (!values.TryGetValue(key, out var value)) return fallback;
      if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ||
          parsed < minimum || parsed > maximum)
        throw new ArgumentException($"Invalid bounded capacity option: {key}");
      return parsed;
    }
  }

  public static string OwnedPath(string path)
    {
      if (string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path) ||
          path.Split('\\', '/').Any(part => part is ".." or "" || part.Contains(':')))
        throw new ArgumentException("Capacity output must be a relative path inside the working directory.");
      var root = Path.GetFullPath(Environment.CurrentDirectory) + Path.DirectorySeparatorChar;
      var resolved = Path.GetFullPath(path);
      if (!resolved.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        throw new ArgumentException("Capacity output escaped the working directory.");
      var directory = new DirectoryInfo(resolved);
      while (directory is not null && directory.FullName.StartsWith(root, StringComparison.OrdinalIgnoreCase))
      {
        if (directory.Exists && directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
          throw new ArgumentException("Capacity output must not traverse reparse points.");
        directory = directory.Parent;
      }
      return path;
  }
}
