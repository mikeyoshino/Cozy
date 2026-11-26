namespace Cozy.Club.Web.Components.UI.Tables;

using Microsoft.AspNetCore.Components;

public partial class CozyRowActions
{
  [Parameter, EditorRequired] public string Label { get; set; } = "";
  [Parameter, EditorRequired] public EventCallback OnEdit { get; set; }
  [Parameter, EditorRequired] public EventCallback OnDelete { get; set; }
  [Parameter] public bool Disabled { get; set; }
  [Parameter] public string? ReadOnlyReason { get; set; }

  private readonly string menuId = $"row-actions-{Guid.NewGuid():N}";
}
