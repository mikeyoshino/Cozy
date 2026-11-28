// Platform boundaries only: the journal and push coordinator are the actual native application sources.
internal static class SecureStorage
{
  internal static Storage Default { get; } = new();
  internal sealed class Storage
  {
    internal readonly Dictionary<string, string> Values = [];
    internal Exception? Failure;
    public Task<string?> GetAsync(string key)
    {
      if (Failure is { } failure) throw failure;
      return Task.FromResult(Values.GetValueOrDefault(key));
    }
    public Task SetAsync(string key, string value)
    {
      if (Failure is { } failure) throw failure;
      Values[key] = value;
      return Task.CompletedTask;
    }
  }
}
internal static class Preferences
{
  public static Store Default { get; } = new();
  internal sealed class Store
  {
    internal readonly Dictionary<string, object> Values = [];
    public T Get<T>(string key, T fallback) => Values.TryGetValue(key, out var value) ? (T)value : fallback;
    public void Set<T>(string key, T value) where T : notnull => Values[key] = value;
  }
}
internal static class FileSystem
{
  public static string AppDataDirectory { get; set; } = "";
}
internal static class MainThread
{
  public static Task InvokeOnMainThreadAsync(Func<Task> action) => action();
}
internal sealed class Shell
{
  public static Shell? Current => null;
  public Navigation Navigation { get; } = new();
}
internal sealed class Navigation
{
  public Task PushAsync(object page) => Task.CompletedTask;
}
namespace Cozy.Mobile.Shared { internal static class NativeSocialTestBoundary { } }
namespace Cozy.User.App.Features.Community
{
  internal sealed class ConversationPage(Cozy.Contracts.Features.Chat.ConversationDto room)
  {
    internal Cozy.Contracts.Features.Chat.ConversationDto Room { get; } = room;
  }
}
