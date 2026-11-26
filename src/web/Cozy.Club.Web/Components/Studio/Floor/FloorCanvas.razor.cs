namespace Cozy.Club.Web.Components.Studio.Floor;

using Cozy.Contracts.Club;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

public sealed record FloorPlacement(int? Cell, string? Kind, int? X, int? Y);

public partial class FloorCanvas
{
  [Inject] private IJSRuntime JS { get; set; } = default!;
  [Parameter, EditorRequired] public IReadOnlyDictionary<int, FloorTable> Items { get; set; } = default!;
  [Parameter] public int? Selected { get; set; }
  [Parameter] public EventCallback<FloorPlacement> OnPlace { get; set; }
  private ElementReference root;
  private IJSObjectReference? module;
  private DotNetObjectReference<FloorCanvas>? reference;
  private bool disposed;

  private static string PreviewBox(string kind)
  {
    var item = new FloorTable(0, "") { Kind = kind };
    return $"-12 -12 {item.Width + 24} {item.Height + 24}";
  }

  protected override async Task OnAfterRenderAsync(bool firstRender)
  {
    if (firstRender)
    {
      var script = await JS.InvokeAsync<IJSObjectReference>("import", "./Components/Studio/Floor/FloorCanvas.razor.js");
      if (disposed)
      {
        await script.DisposeAsync();
        return;
      }

      module = script;
      reference = DotNetObjectReference.Create(this);
      await module.InvokeVoidAsync("attach", root, reference);
    }
  }

  private Task AddFromButton(string kind)
  {
    var item = new FloorTable(0, "") { Kind = kind };
    for (int y = 65; y <= 565 - item.Height; y += 90)
    {
      for (int x = 60; x <= 855 - item.Width; x += 55)
      {
        if (Items.Values.All(other => x + item.Width + 12 <= other.Left || x >= other.Left + other.Width + 12
          || y + item.Height + 12 <= other.Top || y >= other.Top + other.Height + 12))
        {
          return OnPlace.InvokeAsync(new(null, kind, x, y));
        }
      }
    }

    return OnPlace.InvokeAsync(new(null, kind, 320, 235));
  }

  [JSInvokable]
  public Task Place(FloorPlacement placement)
  {
    return disposed ? Task.CompletedTask : OnPlace.InvokeAsync(placement);
  }

  public async ValueTask DisposeAsync()
  {
    disposed = true;
    reference?.Dispose();
    if (module is not null)
    {
      try
      {
        await module.DisposeAsync();
      }
      catch (JSDisconnectedException)
      {
        // The browser already released the canvas.
      }
    }
  }
}
