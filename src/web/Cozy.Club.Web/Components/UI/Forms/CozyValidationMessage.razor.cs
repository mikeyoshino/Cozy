namespace Cozy.Club.Web.Components.UI.Forms;

using Microsoft.AspNetCore.Components;

public partial class CozyValidationMessage
{
  [Parameter] public string? Id { get; set; }
  [Parameter] public string? Message { get; set; }
}
