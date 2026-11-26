namespace Cozy.Club.Web.Components.UI.Tables;

using Microsoft.AspNetCore.Components;

public partial class CozyPagination
{
  [Parameter, EditorRequired] public int Page { get; set; }
  [Parameter, EditorRequired] public int PageSize { get; set; }
  [Parameter, EditorRequired] public int TotalCount { get; set; }
  [Parameter, EditorRequired] public EventCallback<int> PageChanged { get; set; }

  private int PageCount => 1 + Math.Max(0, TotalCount - 1) / PageSize;
  private int First => TotalCount == 0 ? 0 : (Page - 1) * PageSize + 1;
  private int Last => (int)Math.Min((long)Page * PageSize, TotalCount);
}
