namespace Cozy.Club.Web.Components.UI.Forms;

using Microsoft.AspNetCore.Components;

public partial class CozyMultiSelect<TItem, TValue>
{
  [Parameter, EditorRequired] public IReadOnlyList<TItem> Options { get; set; } = [];
  [Parameter, EditorRequired] public Func<TItem, TValue> ItemValue { get; set; } = default!;
  [Parameter, EditorRequired] public Func<TItem, string> ItemText { get; set; } = default!;
  [Parameter] public IReadOnlyList<TValue> Selected { get; set; } = [];
  [Parameter] public EventCallback<IReadOnlyList<TValue>> SelectedChanged { get; set; }
  [Parameter] public string? Placeholder { get; set; }
  [Parameter] public string? Error { get; set; }
  [Parameter] public RenderFragment? LabelAction { get; set; }

  private string ListId => Id + "-options";

  private Task Change(TValue key, bool selected)
  {
    if (Selected.Contains(key) == selected)
    {
      return Task.CompletedTask;
    }

    return SelectedChanged.InvokeAsync(selected ? [.. Selected, key] : Selected.Where(item => !EqualityComparer<TValue>.Default.Equals(item, key)).ToArray());
  }
}
