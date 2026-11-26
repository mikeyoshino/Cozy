namespace Cozy.Club.Web.Components.UI.Forms;

using Microsoft.AspNetCore.Components;

public partial class CozyField
{
  [Parameter, EditorRequired] public string? Id { get; set; }
  [Parameter] public string? Label { get; set; }
  [Parameter] public string? Error { get; set; }
  [Parameter] public RenderFragment? ChildContent { get; set; }
}
