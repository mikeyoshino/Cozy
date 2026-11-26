namespace Cozy.Club.Web.Components.UI;

using Microsoft.AspNetCore.Components;

public partial class CozyButton
{
  [Parameter] public string? Class { get; set; }
  [Parameter] public string? Icon { get; set; }
  [Parameter] public RenderFragment? ChildContent { get; set; }
  [Parameter(CaptureUnmatchedValues = true)] public IReadOnlyDictionary<string, object>? Attributes { get; set; }
}
