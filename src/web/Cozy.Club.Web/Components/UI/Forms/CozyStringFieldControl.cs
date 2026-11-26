namespace Cozy.Club.Web.Components.UI.Forms;

using Microsoft.AspNetCore.Components;

public abstract class CozyStringFieldControl : CozyFieldControl
{
  [Parameter] public string? Value { get; set; }
  [Parameter] public EventCallback<string?> ValueChanged { get; set; }
  [Parameter] public string? Error { get; set; }
  [Parameter] public string? DescriptionId { get; set; }

  protected string? AriaInvalid => string.IsNullOrEmpty(Error) ? null : "true";
  protected string? DescribedBy => string.IsNullOrEmpty(Error) ? DescriptionId : $"{DescriptionId} {Id}-error".TrimStart();
}
