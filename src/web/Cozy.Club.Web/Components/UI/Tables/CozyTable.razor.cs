namespace Cozy.Club.Web.Components.UI.Tables;

using Microsoft.AspNetCore.Components;

public partial class CozyTable<TItem>
{
  [Parameter, EditorRequired] public string Label { get; set; } = "";
  [Parameter, EditorRequired] public IReadOnlyList<TItem> Items { get; set; } = [];
  [Parameter, EditorRequired] public RenderFragment Header { get; set; } = default!;
  [Parameter, EditorRequired] public RenderFragment<TItem> Row { get; set; } = default!;
  [Parameter] public RenderFragment? Pagination { get; set; }
  [Parameter] public RenderFragment? Filters { get; set; }
  [Parameter] public RenderFragment? Actions { get; set; }
  [Parameter] public string? EmptyText { get; set; }
  [Parameter] public int PageSize { get; set; } = 10;

  private int page = 1;

  public void GoToFirstPage()
  {
    page = 1;
  }

  protected override void OnParametersSet()
  {
    ArgumentOutOfRangeException.ThrowIfNegativeOrZero(PageSize);
    page = Math.Min(page, 1 + Math.Max(0, Items.Count - 1) / PageSize);
  }
}
