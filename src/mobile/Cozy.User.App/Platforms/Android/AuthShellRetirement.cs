namespace Cozy.User.App;

using AndroidX.Fragment.App;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls.Platform.Compatibility;

internal static class AuthShellRetirement
{
  public static void RemoveFragments(AppShell shell)
  {
    if (shell.Handler?.MauiContext is not { } context) return;

    var manager = context.Services.GetService<FragmentManager>()
      ?? (context.Context as FragmentActivity)?.SupportFragmentManager
      ?? throw new InvalidOperationException("The authenticated Shell has no Android fragment manager.");
    manager.ExecutePendingTransactions();
    var fragments = manager.Fragments.OfType<ShellItemRendererBase>()
      .Where(fragment => ReferenceEquals(((IShellItemRenderer)fragment).ShellItem.Parent, shell))
      .ToArray();
    if (fragments.Length == 0) return;

    // MAUI 10.0.0 disconnects the renderer but leaves fragments using its activity scope.
    using var transaction = manager.BeginTransaction();
    foreach (var fragment in fragments) transaction.Remove(fragment);
    transaction.CommitNowAllowingStateLoss();
  }
}
