namespace Cozy.User.App.Controls.Inputs;

public sealed class CozyPassword : CozyField
{
  public static readonly BindableProperty ShowTextProperty = BindableProperty.Create(nameof(ShowText),
    typeof(string), typeof(CozyPassword), "Show", propertyChanged: CaptionChanged);
  public static readonly BindableProperty HideTextProperty = BindableProperty.Create(nameof(HideText),
    typeof(string), typeof(CozyPassword), "Hide", propertyChanged: CaptionChanged);

  public CozyPassword()
  {
    Editor.IsPassword = true;
    Autofill = CozyAutofillIntent.CurrentPassword;
    TrailingCommand = new Command(ToggleVisibility);
    UpdateCaption();
  }

  public string ShowText { get => (string)GetValue(ShowTextProperty); set => SetValue(ShowTextProperty, value); }
  public string HideText { get => (string)GetValue(HideTextProperty); set => SetValue(HideTextProperty, value); }

  protected override void OnPropertyChanged(string? propertyName = null)
  {
    base.OnPropertyChanged(propertyName);
    if (Editor is not null && propertyName == nameof(Text) && string.IsNullOrEmpty(Text))
    {
      Editor.IsPassword = true;
      UpdateCaption();
    }
  }

  private void ToggleVisibility()
  {
    var cursor = Editor.CursorPosition;
    var selection = Editor.SelectionLength;
    Editor.IsPassword = !Editor.IsPassword;
    Editor.CursorPosition = cursor;
    Editor.SelectionLength = selection;
    CozyInputAutofill.Apply(Editor, Autofill);
    UpdateCaption();
  }

  private void UpdateCaption() => TrailingText = Editor.IsPassword ? ShowText : HideText;
  private static void CaptionChanged(BindableObject target, object oldValue, object newValue) =>
    ((CozyPassword)target).UpdateCaption();
}
