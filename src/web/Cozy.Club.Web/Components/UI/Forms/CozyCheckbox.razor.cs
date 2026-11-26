namespace Cozy.Club.Web.Components.UI.Forms;

using Microsoft.AspNetCore.Components;

public partial class CozyCheckbox
{
  [Parameter, EditorRequired] public string Label { get; set; } = "";
  [Parameter] public bool Checked { get; set; }
  [Parameter] public EventCallback<bool> CheckedChanged { get; set; }
  [Parameter(CaptureUnmatchedValues = true)] public IReadOnlyDictionary<string, object>? Attributes { get; set; }

  private Task SetCheckedAsync(bool value)
  {
    Checked = value;
    return CheckedChanged.InvokeAsync(value);
  }
}
