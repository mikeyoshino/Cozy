namespace Cozy.Club.Web.Components.UI.Forms;

using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

public partial class CozyShowTimeInput
{
  [Inject] private IJSRuntime JS { get; set; } = default!;

  private ElementReference root;
  private ElementReference toggle;
  private IJSObjectReference? module;
  private bool open;
  private bool focusPicker;
  private bool disposed;
  private string PanelId => Id + "-time-options";
  private TimeOnly SelectedTime => ReadTime(Value) ?? TimeOnly.MinValue;
  private static readonly string[] Formats = ["H:mm", "HH:mm:ss", "HH:mm:ss.FFFFFFF"];

  public static TimeOnly? ReadTime(string? value)
  {
    if (value is { Length: 3 or 4 } && value.All(char.IsAsciiDigit))
    {
      value = value.Insert(value.Length - 2, ":");
    }

    return TimeOnly.TryParseExact(value, Formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
      && time.Ticks % TimeSpan.TicksPerMinute == 0 ? time : null;
  }

  private Task TypeTime(ChangeEventArgs e) => ValueChanged.InvokeAsync(e.Value?.ToString());

  private Task Normalize()
  {
    if (ReadTime(Value) is { } time && Format(time) != Value)
    {
      return ValueChanged.InvokeAsync(Format(time));
    }

    return Task.CompletedTask;
  }

  private static string Format(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

  private Task Choose(bool hours, int number)
  {
    var time = SelectedTime;
    return ValueChanged.InvokeAsync(Format(hours ? new TimeOnly(number, time.Minute) : new TimeOnly(time.Hour, number)));
  }

  private void Toggle()
  {
    open = !open;
    focusPicker = open;
  }

  private async Task Finish()
  {
    open = false;
    await toggle.FocusAsync(preventScroll: true);
  }

  protected override async Task OnAfterRenderAsync(bool firstRender)
  {
    if (firstRender)
    {
      var script = await JS.InvokeAsync<IJSObjectReference>("import", "./Components/UI/Forms/CozyShowTimeInput.razor.js");
      if (disposed)
      {
        await script.DisposeAsync();
        return;
      }

      module = script;
      await module.InvokeVoidAsync("attach", root);
    }

    if (focusPicker && module != null)
    {
      focusPicker = false;
      await module.InvokeVoidAsync("focusSelection", root);
    }
  }

  public async ValueTask DisposeAsync()
  {
    disposed = true;
    if (module != null)
    {
      try
      {
        await module.DisposeAsync();
      }
      catch (JSDisconnectedException)
      {
        // The browser has disconnected.
      }
    }
  }
}
