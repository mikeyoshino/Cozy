namespace Cozy.Club.Web.Components.Pages.Admin;

using Microsoft.AspNetCore.Components;

public partial class AdminLogin
{
  [SupplyParameterFromQuery] public string? Error { get; set; }
}
