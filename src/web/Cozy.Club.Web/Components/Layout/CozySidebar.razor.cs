namespace Cozy.Club.Web.Components.Layout;

using Microsoft.AspNetCore.Components;

public partial class CozySidebar
{
  [SupplyParameterFromQuery(Name = "venue")] private string? VenueId { get; set; }
  private string LinkUrl(string href)
  {
    return Guid.TryParse(VenueId, out var venue)
      ? Microsoft.AspNetCore.WebUtilities.QueryHelpers.AddQueryString(href, "venue", venue.ToString()) : href;
  }

  [Parameter, EditorRequired] public string PageKey { get; set; } = "";
}
