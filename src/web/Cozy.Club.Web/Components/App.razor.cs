namespace Cozy.Club.Web.Components;

using Microsoft.AspNetCore.Components;

public partial class App
{
  [CascadingParameter] private HttpContext Context { get; set; } = default!;
  private bool IsLanding => Context.Request.Path == "/";
}
