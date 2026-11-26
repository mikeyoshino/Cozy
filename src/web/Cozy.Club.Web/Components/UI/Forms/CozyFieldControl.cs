namespace Cozy.Club.Web.Components.UI.Forms;

using Microsoft.AspNetCore.Components;

public abstract class CozyFieldControl : ComponentBase
{
  [Parameter] public string Id { get; set; } = $"cozy-{Guid.NewGuid():N}";
  [Parameter] public string? Label { get; set; }
  [Parameter(CaptureUnmatchedValues = true)] public IReadOnlyDictionary<string, object>? Attributes { get; set; }
}
