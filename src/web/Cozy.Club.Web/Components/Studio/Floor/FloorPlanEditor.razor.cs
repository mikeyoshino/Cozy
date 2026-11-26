namespace Cozy.Club.Web.Components.Studio.Floor;

using Cozy.Contracts.Club;

public partial class FloorPlanEditor
{
  private FloorPlanDetails[] plans = [];
  private FloorPlanDetails? draft;
  private FloorPlanDetails? activePlan;
  private Dictionary<int, FloorTable> objects = [];
  private string? name;
  private int? selected;
  private bool submitted;
  private string? layoutError;

  private string? NameError => submitted && !FloorPlanDetails.ValidName(name, FloorPlanDetails.NameLimit) ? L["FloorNameError"].Value : null;
  private string? SelectedObjectError => submitted && selected is int cell && !ValidObject(objects[cell]) ? L["FloorObjectError"].Value : null;

  protected override async Task LoadAsync()
  {
    plans = await Api.GetAsync<FloorPlanDetails[]>(Venue.Path("floor-plans"));
    activePlan = plans.FirstOrDefault(plan => plan.Id == activePlan?.Id) ?? plans.FirstOrDefault();
  }

  private void SelectPlan(Guid id)
  {
    activePlan = plans.FirstOrDefault(plan => plan.Id == id);
  }

  private async Task ReloadEditorAsync()
  {
    await ReloadAsync();
    if (Error is null && draft is not null && plans.FirstOrDefault(plan => plan.Id == draft.Id) is { } latest)
    {
      Edit(latest);
    }
  }

  private void Create()
  {
    Edit(new FloorPlanDetails(Guid.NewGuid(), "", [], 0));
  }

  private void Edit(FloorPlanDetails plan)
  {
    draft = plan;
    name = plan.Name;
    objects = plan.Tables.ToDictionary(table => table.Cell);
    selected = null;
    submitted = false;
    layoutError = null;
  }

  private void Close()
  {
    draft = null;
    layoutError = null;
  }

  private void Place(FloorPlacement placement)
  {
    if (Busy || draft is null)
    {
      return;
    }

    layoutError = null;
    FloorTable item;
    if (placement.Cell is int id)
    {
      if (!objects.TryGetValue(id, out var existing))
      {
        return;
      }

      item = existing;
    }
    else
    {
      if (placement.Kind is not { } kind || !FloorPlanDetails.Kinds.Contains(kind))
      {
        return;
      }

      if (objects.Count >= FloorPlanDetails.ObjectLimit)
      {
        layoutError = L["FloorLimit", FloorPlanDetails.ObjectLimit];
        return;
      }

      int key = Enumerable.Range(0, FloorPlanDetails.ObjectLimit).First(key => !objects.ContainsKey(key));
      item = new FloorTable(key, "") { Kind = kind };
      var prefix = item.IsTable ? "T" : L[$"FloorKind_{kind}"].Value;
      var number = 1;
      string label;
      do
      {
        label = item.IsTable ? $"{prefix}{number}" : $"{prefix} {number}";
        number++;
      }
      while (objects.Values.Any(table => string.Equals(table.Label.Trim(), label, StringComparison.OrdinalIgnoreCase)));
      item = item with { Label = label };
    }

    if (placement.X is int x && placement.Y is int y)
    {
      item = item with
      {
        X = Math.Clamp(x, item.CanvasInset, FloorPlanDetails.CanvasWidth - item.CanvasInset - item.Width),
        Y = Math.Clamp(y, item.CanvasInset, FloorPlanDetails.CanvasHeight - item.CanvasInset - item.Height)
      };
    }

    objects[item.Cell] = item;
    selected = item.Cell;
  }

  private void RenameObject(string? label)
  {
    if (selected is int cell)
    {
      objects[cell] = objects[cell] with { Label = label ?? "" };
    }
  }

  private void Resize(FloorTable item, int? width, int? height)
  {
    if (width.HasValue != height.HasValue || width is < 1 or > FloorPlanDetails.CanvasWidth ||
      height is < 1 or > FloorPlanDetails.CanvasHeight)
    {
      return;
    }
    var sized = item with { DisplayWidth = width, DisplayHeight = height };
    objects[item.Cell] = sized with
    {
      X = Math.Clamp(item.Left, sized.CanvasInset, FloorPlanDetails.CanvasWidth - sized.CanvasInset - sized.Width),
      Y = Math.Clamp(item.Top, sized.CanvasInset, FloorPlanDetails.CanvasHeight - sized.CanvasInset - sized.Height)
    };
  }

  private void RemoveObject()
  {
    if (selected is int cell)
    {
      objects.Remove(cell);
      selected = null;
      layoutError = null;
    }
  }

  private bool ValidObject(FloorTable table)
  {
    return FloorPlanDetails.ValidName(table.Label, FloorPlanDetails.LabelLimit)
      && !objects.Values.Any(other => other.Cell != table.Cell && string.Equals(other.Label.Trim(), table.Label.Trim(), StringComparison.OrdinalIgnoreCase));
  }

  private async Task SaveAsync()
  {
    if (Busy || draft is null)
    {
      return;
    }

    submitted = true;
    layoutError = null;
    if (objects.Values.FirstOrDefault(table => !ValidObject(table)) is { } invalid)
    {
      selected = invalid.Cell;
      return;
    }

    if (NameError is not null)
    {
      return;
    }

    var input = draft with { Name = name!.Trim(), Tables = objects.Values.OrderBy(table => table.Cell).ToArray() };
    await RunAsync(async () =>
    {
      var saved = await Api.SendAsync<FloorPlanDetails>(HttpMethod.Put, Venue.Path($"floor-plans/{input.Id}"), input);
      plans = plans.Where(plan => plan.Id != saved.Id).Append(saved).OrderBy(plan => plan.Name).ToArray();
      activePlan = saved;
      Close();
    });
  }
}
