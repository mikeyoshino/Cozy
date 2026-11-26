namespace Cozy.Club.Web.Components.UI.Forms;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

public partial class CozyTextInput
{
  [Inject] private IStringLocalizer<OnboardingResource> L { get; set; } = default!;
  [Parameter] public string Type { get; set; } = "text";
  [Parameter] public bool AllowPasswordReveal { get; set; }

  private bool revealed;
  private bool ShowToggle => AllowPasswordReveal && Type == "password";
  private string ToggleLabel => L[revealed ? "HideField" : "ShowField", Label ?? L["Password"].Value];
  private void ToggleVisibility() => revealed = !revealed;
}
