namespace Cozy.Club.Web.Components.UI.Forms;

using Microsoft.AspNetCore.Components;

public partial class CozyDropdown
{
  [Parameter, EditorRequired] public IReadOnlyList<CozySelectOption> Options { get; set; } = [];

  private Task ChangeValue(ChangeEventArgs args) => ValueChanged.InvokeAsync(args.Value?.ToString());
}
