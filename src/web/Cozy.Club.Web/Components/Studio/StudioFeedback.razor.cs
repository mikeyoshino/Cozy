namespace Cozy.Club.Web.Components.Studio;

using Microsoft.AspNetCore.Components;

public partial class StudioFeedback
{
  [Parameter] public bool Busy { get; set; }
  [Parameter] public string? Error { get; set; }
  [Parameter] public string? Notice { get; set; }
  [Parameter] public EventCallback Reload { get; set; }
}
