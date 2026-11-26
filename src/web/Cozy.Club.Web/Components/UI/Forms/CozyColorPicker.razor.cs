namespace Cozy.Club.Web.Components.UI.Forms;

using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

public partial class CozyColorPicker
{
  [Inject] private IJSRuntime JS { get; set; } = default!;
  private ElementReference root;
  private IJSObjectReference? module;
  private bool disposed;
  private string? lastColor;
  private string Color => ArtistColors.IsValid(Value) ? Value!.ToUpperInvariant() : ArtistColors.Palette[0];

  protected override async Task OnAfterRenderAsync(bool firstRender)
  {
    if (firstRender)
    {
      var script = await JS.InvokeAsync<IJSObjectReference>("import", "./Components/UI/Forms/CozyColorPicker.razor.js");
      if (disposed)
      {
        await script.DisposeAsync();
        return;
      }

      module = script;
      await module.InvokeVoidAsync("attach", root);
    }

    if (module is not null && !disposed && Color != lastColor)
    {
      lastColor = Color;
      await module.InvokeVoidAsync("sync", root, Color);
    }
  }

  private Task Changed(ChangeEventArgs e)
  {
    var hex = e.Value?.ToString();
    return ArtistColors.IsValid(hex) ? ValueChanged.InvokeAsync(hex!.ToUpperInvariant()) : Task.CompletedTask;
  }

  public async ValueTask DisposeAsync()
  {
    disposed = true;
    if (module is not null)
    {
      try
      {
        await module.DisposeAsync();
      }
      catch (JSDisconnectedException)
      {
        // A disconnected browser releases its event handlers with the document.
      }
    }
  }
}
