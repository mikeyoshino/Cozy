namespace Cozy.Mobile.Shared;

using Cozy.Mobile.Core.Api;

/// <summary>Where the app talks to the API. Android emulators reach the host via 10.0.2.2.</summary>
public sealed class MobileOptions
{
  public string BaseUrl { get; set; } = "http://10.0.2.2:5080";

  public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);
}

/// <summary>Resolves pages/view models registered in MauiProgram from XAML-instantiated pages.</summary>
public static class ServiceHelper
{
  public static IServiceProvider Services { get; set; } = default!;

  public static T Get<T>() where T : notnull => Services.GetRequiredService<T>();
}
