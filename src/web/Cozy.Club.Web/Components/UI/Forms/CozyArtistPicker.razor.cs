namespace Cozy.Club.Web.Components.UI.Forms;

using Cozy.Contracts.Features.Gigs;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

public partial class CozyArtistPicker
{
  [Inject] private IJSRuntime JS { get; set; } = default!;
  [Parameter, EditorRequired] public string Id { get; set; } = "";
  [Parameter, EditorRequired] public string Label { get; set; } = "";
  [Parameter, EditorRequired] public IReadOnlyList<CatalogArtist> Options { get; set; } = [];
  [Parameter] public IReadOnlyList<Guid> Selected { get; set; } = [];
  [Parameter] public EventCallback<IReadOnlyList<Guid>> SelectedChanged { get; set; }
  [Parameter] public string? Error { get; set; }

  private ElementReference root, input;
  private IJSObjectReference? module;
  private bool open, disposed;
  private string query = "";
  private int active;
  private CatalogArtist[] matches = [];
  private string ListId => Id + "-matches";
  private CatalogArtist? ActiveArtist => open && active >= 0 && active < matches.Length ? matches[active] : null;
  private string? ActiveOptionId => ActiveArtist is { } artist ? OptionId(artist) : null;
  private string OptionId(CatalogArtist artist) => $"{Id}-{artist.Id:N}";

  protected override void OnParametersSet()
  {
    if (open)
    {
      Filter();
    }
  }

  protected override async Task OnAfterRenderAsync(bool firstRender)
  {
    if (firstRender)
    {
      var script = await JS.InvokeAsync<IJSObjectReference>("import", "./Components/UI/Forms/CozyArtistPicker.razor.js");
      if (disposed)
      {
        await script.DisposeAsync();
        return;
      }

      module = script;
      await module.InvokeVoidAsync("attach", root);
    }
  }

  private void Filter()
  {
    matches = Options.Where(artist => !Selected.Contains(artist.Id)
      && artist.Name.Contains(query.Trim(), StringComparison.CurrentCultureIgnoreCase)).ToArray();
    active = Math.Clamp(active, 0, Math.Max(0, matches.Length - 1));
  }

  private void Show()
  {
    open = true;
    active = 0;
    Filter();
  }

  private void Close()
  {
    open = false;
    query = "";
  }

  private void Search(ChangeEventArgs e)
  {
    query = e.Value?.ToString() ?? "";
    Show();
  }

  private async Task Toggle()
  {
    if (open)
    {
      Close();
      return;
    }

    await input.FocusAsync();
    Show();
  }

  private async Task Choose(CatalogArtist artist)
  {
    Close();
    if (!Selected.Contains(artist.Id))
    {
      await SelectedChanged.InvokeAsync([.. Selected, artist.Id]);
    }
  }

  private Task Remove(Guid id) => SelectedChanged.InvokeAsync(Selected.Where(value => value != id).ToArray());

  private async Task KeyDown(KeyboardEventArgs e)
  {
    switch (e.Key)
    {
      case "ArrowDown":
      case "ArrowUp":
        if (!open)
        {
          Show();
        }
        else if (matches.Length > 0)
        {
          active = (active + (e.Key == "ArrowDown" ? 1 : -1) + matches.Length) % matches.Length;
        }

        if (module is not null && ActiveOptionId is { } option)
        {
          await module.InvokeVoidAsync("reveal", option);
        }
        break;
      case "Enter" when ActiveArtist is { } artist:
        await Choose(artist);
        break;
      case "Escape":
        Close();
        break;
    }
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
        // The component's DOM has already been released.
      }
    }
  }
}
