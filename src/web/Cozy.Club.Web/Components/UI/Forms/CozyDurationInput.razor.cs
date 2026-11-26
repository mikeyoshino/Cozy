namespace Cozy.Club.Web.Components.UI.Forms;

using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

public partial class CozyDurationInput
{
  [Parameter] public int Min { get; set; } = 1;
  [Parameter] public int Max { get; set; } = 1439;

  private int? Current => int.TryParse(Value, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null;
  private string? ValueText => Current is { } minutes ? L["DurationValue", minutes].Value : null;

  private Task TypeMinutes(ChangeEventArgs e) => ValueChanged.InvokeAsync(e.Value?.ToString());

  private Task Adjust(int delta)
  {
    var next = Current is { } value ? Math.Clamp((long)value + delta, Min, Max) : Min;
    return ValueChanged.InvokeAsync(next.ToString(CultureInfo.InvariantCulture));
  }

  private Task KeyDown(KeyboardEventArgs e) => e.Key switch
  {
    "ArrowUp" => Adjust(1),
    "ArrowDown" => Adjust(-1),
    _ => Task.CompletedTask
  };
}
