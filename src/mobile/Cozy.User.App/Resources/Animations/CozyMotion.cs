namespace Cozy.User.App.Animations;

using Microsoft.Maui.Controls;

/// <summary>
/// The app's shared motion language: a small set of duration/easing tokens and awaitable helpers that
/// every animated appearance in the UI is built from, instead of ad-hoc per-page numbers.
/// </summary>
/// <remarks>
/// Durations follow the product motion spec: <see cref="Fast"/> for press feedback, <see cref="Base"/>
/// for content transitions, <see cref="Sheet"/> for bottom sheets and <see cref="Modal"/> for dialogs.
/// Entrances use <see cref="Enter"/> (CubicOut), exits use <see cref="Exit"/> (CubicIn) and small fades
/// use <see cref="Soft"/> (SinOut).
/// <para>
/// Every helper is cancel-safe: it cancels earlier tweens on the same view before starting, and a page
/// being torn down mid-animation never throws out of the helper. Starting a new animation on the same
/// view supersedes the previous one; the stale await completes without side effects.
/// </para>
/// </remarks>
public static class CozyMotion
{
  /// <summary>Press feedback.</summary>
  public const uint Fast = 160;

  /// <summary>Content fades and sheet content swaps.</summary>
  public const uint Base = 240;

  /// <summary>Bottom sheets sliding in and out.</summary>
  public const uint Sheet = 340;

  /// <summary>Dialogs and modal panels.</summary>
  public const uint Modal = 300;

  /// <summary>Entrance easing.</summary>
  public static Easing Enter => Easing.CubicOut;

  /// <summary>Exit easing.</summary>
  public static Easing Exit => Easing.CubicIn;

  /// <summary>Small fade easing.</summary>
  public static Easing Soft => Easing.SinOut;

  /// <summary>
  /// Starts the animation and returns immediately; exceptions from a view that is already gone are
  /// swallowed so fire-and-forget callers never leak an unobserved task.
  /// </summary>
  public static void Fire(Func<Task> animation)
  {
    _ = RunSafelyAsync(animation);
  }

  /// <summary>Slides a view up from <paramref name="from"/> translation to its resting position.</summary>
  public static async Task SlideUpAsync(
    VisualElement? view,
    double from,
    uint duration = Sheet,
    Easing? easing = null)
  {
    if (view is null)
    {
      return;
    }

    await RunSafelyAsync(async () =>
    {
      view.CancelAnimations();
      view.TranslationY = from;
      await view.TranslateToAsync(0, 0, duration, easing ?? Enter);
    });
  }

  /// <summary>Slides a view down to <paramref name="to"/> translation with the exit easing.</summary>
  public static async Task SlideDownAsync(
    VisualElement? view,
    double to,
    uint duration = Sheet,
    Easing? easing = null)
  {
    if (view is null)
    {
      return;
    }

    await RunSafelyAsync(async () =>
    {
      view.CancelAnimations();
      await view.TranslateToAsync(0, to, duration, easing ?? Exit);
    });
  }

  /// <summary>Fades a view from one opacity to another.</summary>
  public static async Task FadeAsync(
    VisualElement? view,
    double from,
    double to,
    uint duration = Base,
    Easing? easing = null)
  {
    if (view is null)
    {
      return;
    }

    await RunSafelyAsync(async () =>
    {
      view.CancelAnimations();
      view.Opacity = from;
      await view.FadeToAsync(to, duration, easing ?? Soft);
    });
  }

  /// <summary>Fades a view in from transparent.</summary>
  public static Task FadeInAsync(VisualElement? view, uint duration = Base) =>
    FadeAsync(view, 0, 1, duration, Enter);

  /// <summary>Fades a view out to transparent.</summary>
  public static Task FadeOutAsync(VisualElement? view, uint duration = Base) =>
    FadeAsync(view, view?.Opacity ?? 1, 0, duration, Soft);

  /// <summary>
  /// Fades a view in while it slides up <paramref name="offset"/> pixels, the standard entrance for
  /// chips, pills, rows and cards.
  /// </summary>
  public static async Task FadeSlideInAsync(
    VisualElement? view,
    double offset = 10,
    uint duration = Base,
    int delayMs = 0)
  {
    if (view is null)
    {
      return;
    }

    if (delayMs > 0)
    {
      await Task.Delay(delayMs);
    }

    await RunSafelyAsync(async () =>
    {
      view.CancelAnimations();
      view.Opacity = 0;
      view.TranslationY = offset;
      await Task.WhenAll(
        view.FadeToAsync(1, duration, Enter),
        view.TranslateToAsync(0, 0, duration, Enter));
    });
  }

  /// <summary>
  /// Staggered entrance for a list of rows: 30 ms apart by default, with the stagger capped so a long
  /// list still finishes together (the tail rows share the last delay).
  /// </summary>
  public static Task StaggerInAsync(
    IEnumerable<VisualElement>? views,
    double offset = 10,
    uint duration = Base,
    int stepMs = 30,
    int maxStaggered = 6)
  {
    if (views is null)
    {
      return Task.CompletedTask;
    }

    var rows = views.ToList();
    var animationTasks = new List<Task>(rows.Count);

    for (var index = 0; index < rows.Count; index++)
    {
      var delay = Math.Min(index, maxStaggered) * stepMs;
      animationTasks.Add(FadeSlideInAsync(rows[index], offset, duration, delay));
    }

    return Task.WhenAll(animationTasks);
  }

  /// <summary>
  /// The 1 → 0.94 → 1 press feedback used on every tappable control. The second leg is a little faster
  /// so the button springs back decisively.
  /// </summary>
  public static async Task PressScaleAsync(VisualElement? view, double pressedScale = 0.94)
  {
    if (view is null)
    {
      return;
    }

    await RunSafelyAsync(async () =>
    {
      view.CancelAnimations();
      await view.ScaleToAsync(pressedScale, Fast, Soft);
      await view.ScaleToAsync(1, Fast - 30, Enter);
    });
  }

  /// <summary>Subtle scale bounce used for chip selection and count changes.</summary>
  public static async Task ScaleBounceAsync(VisualElement? view, double peak = 1.06)
  {
    if (view is null)
    {
      return;
    }

    await RunSafelyAsync(async () =>
    {
      view.CancelAnimations();
      await view.ScaleToAsync(peak, Fast, Enter);
      await view.ScaleToAsync(1, Fast, Soft);
    });
  }

  /// <summary>
  /// Chip selection: a quick dissolve while the style flips at the darkest point of the fade (so the
  /// background/foreground change reads as a cross-fade, not a jump) plus a subtle scale bounce.
  /// </summary>
  public static async Task SelectChipAsync(VisualElement? chip, Action applyStyle)
  {
    ArgumentNullException.ThrowIfNull(applyStyle);

    if (chip is null)
    {
      applyStyle();
      return;
    }

    await RunSafelyAsync(async () =>
    {
      chip.CancelAnimations();
      await chip.FadeToAsync(0.45, Fast / 2, Exit);
      applyStyle();
      await Task.WhenAll(
        chip.FadeToAsync(1, Base, Enter),
        chip.ScaleToAsync(1.05, Fast, Enter));
      await chip.ScaleToAsync(1, Fast, Soft);
    });
  }

  /// <summary>
  /// Content swap inside the sheet: outgoing content fades and slides down, then the incoming content
  /// fades and slides up. Sequential (not overlapping) so the caller can populate the incoming content
  /// between the two phases without showing a half-updated view.
  /// </summary>
  public static async Task SwapAsync(VisualElement? outgoing, VisualElement? incoming, Action populate)
  {
    ArgumentNullException.ThrowIfNull(populate);

    await RunSafelyAsync(async () =>
    {
      if (outgoing is not null && incoming is not null && ReferenceEquals(outgoing, incoming))
      {
        // A single view swapping its own data: fade it out, repopulate, then back in.
        outgoing.CancelAnimations();
        await Task.WhenAll(
          outgoing.FadeToAsync(0, Fast, Exit),
          outgoing.TranslateToAsync(0, 10, Fast, Exit));
        populate();
        outgoing.TranslationY = 18;
        await Task.WhenAll(
          outgoing.FadeToAsync(1, Base, Enter),
          outgoing.TranslateToAsync(0, 0, Base, Enter));
        return;
      }

      if (outgoing is not null && outgoing.IsVisible)
      {
        outgoing.CancelAnimations();
        await Task.WhenAll(
          outgoing.FadeToAsync(0, Fast, Exit),
          outgoing.TranslateToAsync(0, 10, Fast, Exit));
        outgoing.IsVisible = false;
        outgoing.Opacity = 1;
        outgoing.TranslationY = 0;
      }

      populate();

      if (incoming is not null)
      {
        incoming.CancelAnimations();
        incoming.IsVisible = true;
        incoming.Opacity = 0;
        incoming.TranslationY = 18;
        await Task.WhenAll(
          incoming.FadeToAsync(1, Base, Enter),
          incoming.TranslateToAsync(0, 0, Base, Enter));
      }
    });
  }

  private static async Task RunSafelyAsync(Func<Task> animation)
  {
    try
    {
      await animation().ConfigureAwait(true);
    }
    catch (Exception)
    {
      // A tween can be aborted by a newer tween, or the page can disappear mid-animation. Neither is a
      // user-visible failure, and the UI state is always reconciled by the code that started the motion.
    }
  }
}
