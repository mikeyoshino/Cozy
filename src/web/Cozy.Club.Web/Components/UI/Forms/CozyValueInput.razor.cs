namespace Cozy.Club.Web.Components.UI.Forms;

using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

public partial class CozyValueInput<TValue> where TValue : struct
{
  [Inject] private IStringLocalizer<SharedResource> Text { get; set; } = default!;
  [Parameter] public string Type { get; set; } = "number";
  [Parameter] public TValue Value { get; set; }
  [Parameter] public EventCallback<TValue> ValueChanged { get; set; }
  private string? validationError;
  private string? Formatted => Value switch
  {
    DateOnly day => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
    TimeOnly time => time.ToString("HH:mm", CultureInfo.InvariantCulture),
    DateTime instant => instant.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture),
    _ => Convert.ToString(Value, CultureInfo.InvariantCulture)
  };

  private async Task ChangeAsync(ChangeEventArgs args)
  {
    if (BindConverter.TryConvertTo<TValue>(args.Value, CultureInfo.InvariantCulture, out var result))
    {
      validationError = null;
      await ValueChanged.InvokeAsync(result);
    }
    else
    {
      validationError = Text["InvalidText"];
    }
  }
}
