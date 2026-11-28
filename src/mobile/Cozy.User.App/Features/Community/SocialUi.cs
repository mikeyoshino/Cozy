namespace Cozy.User.App.Features.Community;

using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Core.Social;
using Cozy.Mobile.Shared;
using Microsoft.Maui.Controls.Shapes;

internal static class SocialUi
{
  internal static readonly Color Background = Color.FromArgb("#101010"), Surface = Color.FromArgb("#1C1C1C"),
    Ink = Color.FromArgb("#F3F3F3"), Muted = Color.FromArgb("#A8A8A8"),
    Accent = Color.FromArgb("#E64853"), Sky = Color.FromArgb("#87CEEB"), SkyInk = Color.FromArgb("#102A3A");
  internal static Label Text(string text, double size = 14, bool bold = false) =>
    new() { Text = text, TextColor = Ink, FontSize = size, FontFamily = bold ? "GoogleSansBold" : "GoogleSans",
      LineBreakMode = LineBreakMode.WordWrap };
  internal static Button Button(string text, Func<Task> action, bool primary = false, Func<bool>? canExecute = null)
  {
    var button = new Button { Text = text, MinimumHeightRequest = 48, Padding = new Thickness(12, 6),
      BackgroundColor = primary ? Accent : Surface, TextColor = Ink, CornerRadius = 16, FontSize = 14 };
    button.Clicked += async (_, _) =>
    {
      if (!button.IsEnabled || canExecute?.Invoke() == false) return;
      button.IsEnabled = false;
      try { await action(); }
      finally { button.IsEnabled = canExecute?.Invoke() ?? true; }
    };
    return button;
  }
  internal static Task<string?> ReportReason(Page page, string title) => Pick(page, title,
    ["harassment", "spam", "unsafe", "other"], key => SocialText.Get("social.report." + key));
  internal static async Task<string?> Pick(Page page, string title, string[] keys, Func<string, string> label)
  {
    var selected = await page.DisplayActionSheetAsync(title, SocialText.Get("social.cancel"), null, keys.Select(label).ToArray());
    return keys.FirstOrDefault(key => label(key) == selected);
  }
  internal static Border Card(View content, Thickness? padding = null) =>
    new() { Content = content, BackgroundColor = Surface, Padding = padding ?? new Thickness(16), StrokeThickness = 0,
      StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(18) } };
  internal static View RowTemplate()
  {
    var avatar = Card(Text("♪", 22, true), new Thickness(12));
    avatar.WidthRequest = avatar.HeightRequest = 52;
    var image = new Image { Aspect = Aspect.AspectFill, WidthRequest = 52, HeightRequest = 52 };
    var heading = Text("", 15, true);
    var preview = Text("", 13); preview.TextColor = Muted; preview.MaxLines = 2;
    var chips = Text("", 11); chips.TextColor = Accent;
    var meta = Text("", 11); meta.HorizontalTextAlignment = TextAlignment.End; meta.TextColor = Muted;
    var badge = Text("", 12, true); badge.TextColor = Accent; badge.HorizontalTextAlignment = TextAlignment.End;
    var content = new Grid { ColumnDefinitions = new() { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) },
      ColumnSpacing = 12, Padding = new Thickness(18, 14) };
    content.Add(avatar, 0); content.Add(new VerticalStackLayout { Spacing = 4, Children = { heading, preview, chips } }, 1);
    content.Add(new VerticalStackLayout { Spacing = 8, Children = { meta, badge } }, 2);
    var section = Text("", 11, true); section.TextColor = Muted; section.Margin = new Thickness(18, 20, 18, 4);
    var root = new VerticalStackLayout { Children = { section, content, new BoxView { Color = Color.FromArgb("#303030"), HeightRequest = 1, Margin = new Thickness(18, 0) } } };
    root.BindingContextChanged += (_, _) =>
    {
      if (root.BindingContext is not SocialRow row) return;
      section.Text = row.Section; section.IsVisible = !string.IsNullOrEmpty(row.Section);
      heading.Text = row.Title; preview.Text = row.Preview; chips.Text = row.Chips; chips.IsVisible = row.Chips.Length > 0;
      meta.Text = row.Time; badge.Text = row.Badge;
      if (row.Avatar is { } uri) { image.Source = uri; avatar.Content = image; }
      else avatar.Content = Text(row.Title.Length == 0 ? "♪" : row.Title[..1], 22, true);
    };
    return root;
  }
}

internal sealed record SocialRow(string Title, string Preview, string Chips, string Time, string Badge, object Item, string Section = "", string? Avatar = null);

public abstract class SocialPage : ContentPage
{
  protected readonly ISocialApi Api = ServiceHelper.Get<ISocialApi>();
  protected readonly SocialSession Session = ServiceHelper.Get<SocialSession>();
  protected CancellationTokenSource? Active;
  protected long Generation;
  protected Label Status = SocialUi.Text("", 12);
  protected bool Live => Active is { IsCancellationRequested: false } && Session.Current(Generation);
  protected CancellationToken Ct => Active?.Token ?? new CancellationToken(true);
  protected SocialPage()
  {
    BackgroundColor = SocialUi.Background;
    Shell.SetNavBarIsVisible(this, false);
    Shell.SetTabBarIsVisible(this, false);
    Status.TextColor = SocialUi.Muted;
    Status.Margin = new Thickness(18, 4);
  }
  protected override void OnAppearing()
  {
    base.OnAppearing();
    Generation = Session.Generation;
    Active?.Dispose();
    Active = CancellationTokenSource.CreateLinkedTokenSource(Session.Lifetime);
    Session.StateChanged += SessionState;
  }
  protected override void OnDisappearing()
  {
    Session.StateChanged -= SessionState;
    Active?.Cancel();
    base.OnDisappearing();
  }
  private void SessionState() => Dispatcher.Dispatch(() =>
  {
    if (!Live && Session.AccountId != Guid.Empty) return;
    Status.Text = Session.State;
    if (Session.AccountId == Guid.Empty) ClearPrivateState();
  });
  protected virtual void ClearPrivateState() { }
  public void Retire()
  {
    Active?.Cancel();
    Session.StateChanged -= SessionState;
    ClearPrivateState();
    Content = null;
  }
  protected async Task Run(Func<Task> operation)
  {
    try { await operation(); }
    catch (OperationCanceledException) when (!Live) { }
    catch (HttpRequestException) { if (Live) Status.Text = SocialText.Get("social.offline"); }
    catch (OperationCanceledException) { if (Live) Status.Text = SocialText.Get("social.timeout"); }
    catch (System.Security.Cryptography.CryptographicException) { if (Live) Status.Text = SocialText.Get("social.drafts.secure"); }
    catch (SendJournalStorageException) { if (Live) Status.Text = SocialText.Get("social.drafts.storage"); }
    catch (SendJournalLimitException exception) { if (Live) Status.Text = SocialText.Get(exception.Message); }
    catch (IOException) { if (Live) Status.Text = SocialText.Get("social.drafts.storage"); }
    catch (UnauthorizedAccessException) { if (Live) Status.Text = SocialText.Get("social.drafts.storage"); }
  }
  protected T? Data<T>(ApiResult<T> result)
  {
    if (!Live) return default;
    if (!result.Success) { Status.Text = SocialText.Error(result.HttpStatus, result.Code); return default; }
    return result.Data;
  }
}
