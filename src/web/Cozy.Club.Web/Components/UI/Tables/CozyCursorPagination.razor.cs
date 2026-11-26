namespace Cozy.Club.Web.Components.UI.Tables;

using Microsoft.AspNetCore.Components;

public partial class CozyCursorPagination
{
  [Parameter] public bool HasPrevious { get; set; }
  [Parameter] public bool HasNext { get; set; }
  [Parameter] public EventCallback Previous { get; set; }
  [Parameter] public EventCallback Next { get; set; }
}
