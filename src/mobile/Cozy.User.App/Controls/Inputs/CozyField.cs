namespace Cozy.User.App.Controls.Inputs;

using System.Windows.Input;

public class CozyField : ContentView
{
  public static readonly BindableProperty TextProperty = BindableProperty.Create(nameof(Text), typeof(string),
    typeof(CozyField), string.Empty, BindingMode.TwoWay, propertyChanged: Refresh);
  public static readonly BindableProperty LabelProperty = FieldProperty(nameof(Label), string.Empty);
  public static readonly BindableProperty PlaceholderProperty = FieldProperty(nameof(Placeholder), string.Empty);
  public static readonly BindableProperty HelperTextProperty = FieldProperty(nameof(HelperText), string.Empty);
  public static readonly BindableProperty ErrorTextProperty = FieldProperty(nameof(ErrorText), string.Empty);
  public static readonly BindableProperty ReadOnlyProperty = BindableProperty.Create(nameof(ReadOnly),
    typeof(bool), typeof(CozyField), false, propertyChanged: Refresh);
  public static readonly BindableProperty MaxLengthProperty = BindableProperty.Create(nameof(MaxLength),
    typeof(int), typeof(CozyField), int.MaxValue, validateValue: (_, value) => (int)value > 0, propertyChanged: Refresh);
  public static readonly BindableProperty ReturnTypeProperty = BindableProperty.Create(nameof(ReturnType),
    typeof(ReturnType), typeof(CozyField), Microsoft.Maui.ReturnType.Done, propertyChanged: Refresh);
  public static readonly BindableProperty ReturnCommandProperty = BindableProperty.Create(nameof(ReturnCommand),
    typeof(ICommand), typeof(CozyField), null, propertyChanged: Refresh);
  public static readonly BindableProperty ReturnCommandParameterProperty = BindableProperty.Create(
    nameof(ReturnCommandParameter), typeof(object), typeof(CozyField), null, propertyChanged: Refresh);
  public static readonly BindableProperty AutofillProperty = BindableProperty.Create(nameof(Autofill),
    typeof(CozyAutofillIntent), typeof(CozyField), CozyAutofillIntent.Username, propertyChanged: Refresh);
  public static readonly BindableProperty TrailingTextProperty = FieldProperty(nameof(TrailingText), string.Empty);
  public static readonly BindableProperty TrailingCommandProperty = BindableProperty.Create(nameof(TrailingCommand),
    typeof(ICommand), typeof(CozyField), null, propertyChanged: Refresh);
  public static readonly BindableProperty EnabledProperty = IsEnabledProperty;

  protected Entry Editor { get; }
  private readonly Label _label;
  private readonly Label _helper;
  private readonly Border _border;
  private readonly Button _action;

  public CozyField()
  {
    Editor = new Entry { HorizontalOptions = LayoutOptions.Fill };
    Editor.SetDynamicResource(StyleProperty, "CozyInputEntry");
    _label = new Label();
    _label.SetDynamicResource(StyleProperty, "CozyInputLabel");
    _helper = new Label();
    _helper.SetDynamicResource(StyleProperty, "CozyInputLabel");
    _action = new Button();
    _action.SetDynamicResource(StyleProperty, "CozyInputAction");
    var row = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)] };
    row.Add(Editor);
    row.Add(_action, 1);
    _border = new Border { Content = row };
    _border.SetDynamicResource(StyleProperty, "CozyInputBorder");
    Content = new VerticalStackLayout { Spacing = 6, Children = { _label, _border, _helper } };
    Editor.TextChanged += (_, args) => { if (Text != args.NewTextValue) Text = args.NewTextValue ?? string.Empty; };
    Editor.Focused += (_, _) => UpdateStroke();
    Editor.Unfocused += (_, _) => UpdateStroke();
    Editor.Completed += (_, args) => Completed?.Invoke(this, args);
    Editor.HandlerChanged += (_, _) => CozyInputAutofill.Apply(Editor, Autofill);
    UpdateField();
  }

  public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
  public string Label { get => (string)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
  public string Placeholder { get => (string)GetValue(PlaceholderProperty); set => SetValue(PlaceholderProperty, value); }
  public string HelperText { get => (string)GetValue(HelperTextProperty); set => SetValue(HelperTextProperty, value); }
  public string ErrorText { get => (string)GetValue(ErrorTextProperty); set => SetValue(ErrorTextProperty, value); }
  public bool ReadOnly { get => (bool)GetValue(ReadOnlyProperty); set => SetValue(ReadOnlyProperty, value); }
  public bool Enabled { get => IsEnabled; set => IsEnabled = value; }
  public int MaxLength { get => (int)GetValue(MaxLengthProperty); set => SetValue(MaxLengthProperty, value); }
  public ReturnType ReturnType { get => (ReturnType)GetValue(ReturnTypeProperty); set => SetValue(ReturnTypeProperty, value); }
  public ICommand? ReturnCommand { get => (ICommand?)GetValue(ReturnCommandProperty); set => SetValue(ReturnCommandProperty, value); }
  public object? ReturnCommandParameter { get => GetValue(ReturnCommandParameterProperty); set => SetValue(ReturnCommandParameterProperty, value); }
  public CozyAutofillIntent Autofill { get => (CozyAutofillIntent)GetValue(AutofillProperty); set => SetValue(AutofillProperty, value); }
  public string TrailingText { get => (string)GetValue(TrailingTextProperty); set => SetValue(TrailingTextProperty, value); }
  public ICommand? TrailingCommand { get => (ICommand?)GetValue(TrailingCommandProperty); set => SetValue(TrailingCommandProperty, value); }
  public event EventHandler? Completed;
  public void FocusEditor() => Editor.Focus();

  protected override void OnPropertyChanged(string? propertyName = null)
  {
    base.OnPropertyChanged(propertyName);
    if (Editor is not null && propertyName is nameof(IsEnabled) or nameof(AutomationId)) UpdateField();
  }

  private static BindableProperty FieldProperty(string name, string value) =>
    BindableProperty.Create(name, typeof(string), typeof(CozyField), value, propertyChanged: Refresh);
  private static void Refresh(BindableObject target, object oldValue, object newValue) => ((CozyField)target).UpdateField();

  private void UpdateField()
  {
    if (Editor is null) return;
    if (Editor.Text != Text) Editor.Text = Text;
    Editor.Placeholder = Placeholder;
    Editor.IsReadOnly = ReadOnly;
    Editor.IsEnabled = IsEnabled;
    Editor.MaxLength = MaxLength;
    Editor.ReturnType = ReturnType;
    Editor.ReturnCommand = ReturnCommand;
    Editor.ReturnCommandParameter = ReturnCommandParameter;
    if (Editor.AutomationId is null && AutomationId is not null) Editor.AutomationId = AutomationId + "-editor";
    _label.Text = Label;
    _label.IsVisible = !string.IsNullOrWhiteSpace(Label);
    var error = !string.IsNullOrWhiteSpace(ErrorText);
    _helper.Text = error ? ErrorText : HelperText;
    _helper.IsVisible = !string.IsNullOrWhiteSpace(_helper.Text);
    _helper.SetDynamicResource(Microsoft.Maui.Controls.Label.TextColorProperty, error ? "CozyError" : "CozySub");
    SemanticProperties.SetDescription(Editor, Label);
    SemanticProperties.SetHint(Editor, _helper.Text);
    _action.Text = TrailingText;
    _action.Command = TrailingCommand;
    _action.IsEnabled = IsEnabled && !ReadOnly;
    _action.IsVisible = !string.IsNullOrWhiteSpace(TrailingText);
    CozyInputAutofill.Apply(Editor, Autofill);
    Opacity = IsEnabled ? 1 : .55;
    UpdateStroke();
  }

  private void UpdateStroke() => _border.SetDynamicResource(Border.StrokeProperty,
    !string.IsNullOrWhiteSpace(ErrorText) ? "CozyError" : Editor.IsFocused ? "CozyAccent" : "CozyFieldLine");
}
