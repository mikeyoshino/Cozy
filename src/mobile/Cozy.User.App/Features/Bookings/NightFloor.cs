namespace Cozy.User.App.Features.Bookings;

using Cozy.Contracts.Features.Bookings;
using Cozy.Mobile.Core.Bookings;
using static NightUi;

/// <summary>The native hit targets use the Studio plan's 900 by 610 coordinate space.</summary>
internal sealed class NightFloor : AbsoluteLayout
{
  private readonly Dictionary<Guid, View> views = [];
  private IReadOnlyList<BookingFloorObject> objects = [];
  private readonly Func<Guid, Task> select;
  internal NightFloor(Func<Guid, Task> select)
  {
    this.select = select; BackgroundColor = Color.FromArgb("#211e23"); HeightRequest = 235;
    SizeChanged += (_, _) => Place();
    SemanticProperties.SetDescription(this, T("FloorMap"));
  }

  internal void Apply(BookingOptions options, NightSelection draft, Func<BookingTableOption, string> status)
  {
    objects = options.FloorObjects;
    var ids = objects.Select(o => o.ObjectId).ToHashSet();
    foreach (var stale in views.Keys.Where(id => !ids.Contains(id)).ToArray())
    { Remove(views[stale]); views.Remove(stale); }
    foreach (var o in objects)
    {
      var table = options.Tables.FirstOrDefault(t => t.TableId == o.TableId);
      views.TryGetValue(o.ObjectId, out var view);
      var button = view as Button;
      if (table is not null)
      {
        if (button is null)
        {
          if (view is not null)
          {
            Remove(view);
          }

          button = NightSurface.Button("", () => select(table.TableId));
          button.Padding = 0; button.MinimumHeightRequest = 0; button.MinimumWidthRequest = 0;
          button.CornerRadius = o.Kind == "round" ? 100 : o.Kind == "sofa" ? 8 : 4;
          button.FontSize = 10; button.BorderWidth = 1;
          views[o.ObjectId] = button; Add(button);
        }
        button.Text = table.Code + "\n" + T("Seats", table.Capacity);
        button.IsEnabled = draft.CanSelect(table);
        button.BackgroundColor = draft.Table?.TableId == table.TableId ? NightSurface.Red : button.IsEnabled ? Color.FromArgb("#4a2b36") : Color.FromArgb("#353139");
        button.BorderColor = button.IsEnabled ? Color.FromArgb("#be6177") : Color.FromArgb("#535058");
        SemanticProperties.SetDescription(button, table.Code + ", " + T("Seats", table.Capacity) + ", " + status(table));
      }
      else
      {
        if (view is not Label label)
        {
          if (view is not null)
          {
            Remove(view);
          }

          label = NightSurface.Label("", 10, true, NightSurface.Muted);
          label.HorizontalTextAlignment = TextAlignment.Center;
          views[o.ObjectId] = label; Add(label);
        }
        label.Text = o.Label; label.BackgroundColor = o.Kind == "stage" ? Color.FromArgb("#40313c") : Color.FromArgb("#342f35");
      }
    }
    Place();
  }
  private void Place()
  {
    if (Width <= 0)
    {
      return;
    }

    var scale = Width / 900;
    if (Math.Abs(HeightRequest - 610 * scale) > 0.5)
    {
      HeightRequest = 610 * scale;
    }

    foreach (var o in objects)
    {
      if (views.TryGetValue(o.ObjectId, out var view))
      {
        SetLayoutBounds((BindableObject)view, new Rect(o.X * scale, o.Y * scale, o.Width * scale, o.Height * scale));
      }
    }
  }
}
