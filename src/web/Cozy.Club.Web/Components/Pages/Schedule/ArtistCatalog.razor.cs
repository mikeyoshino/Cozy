namespace Cozy.Club.Web.Components.Pages.Schedule;

using Cozy.Club.Web.Components.UI.Forms;
using Cozy.Club.Web.Components.UI.Tables;
using Cozy.Contracts.Club;
using Cozy.Contracts.Features.Gigs;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;

public partial class ArtistCatalog
{
  [Inject] private IJSRuntime Js { get; set; } = default!;

  private CozyTable<CatalogArtist>? table;
  private ElementReference editor;
  private bool showDialogAfterRender;
  private bool EditorOpen;
  private CatalogArtist[] Artists = [];
  private CatalogArtist[] Filtered = [];
  private GenreOption[] Genres = [];
  private CatalogArtist? Editing;
  private CatalogArtist? deleting;
  private ElementReference deleteDialog;
  private bool openDeleteAfterRender;
  private string Search = "", Name = "";
  private Guid? GenreFilter;
  private ElementReference genreDialog;
  private bool openGenreAfterRender;
  private bool validateGenre;
  private string? Color;
  private bool validate;
  private IBrowserFile? selectedFile;
  private Guid fileInputKey;
  private Guid fileSelectionId;
  private string? SelectedFileName;
  private string? FileError;
  private bool AddingGenre;
  private string? NewGenreName;
  private string? ArtistType;
  private CozySelectOption[] ArtistTypes => [new("solo", L["SoloArtist"]), new("band", L["Band"])];
  private IReadOnlyList<Guid> SelectedGenres = [];
  private string? GenreNameError => validateGenre && (string.IsNullOrWhiteSpace(NewGenreName) || NewGenreName.Trim().Length > 120 || NewGenreName.Trim().Any(char.IsControl))
    ? L["GenreNameInvalid"].Value : null;
  private bool CanManage => Venue.Has(ClubPermission.ArtistsManage);
  private string? NameError
  {
    get
    {
      if (!validate)
      {
        return null;
      }

      if (string.IsNullOrWhiteSpace(Name) || Name.Length > 160 || Name.Any(char.IsControl))
      {
        return L["ArtistNameRequired"];
      }

      return Artists.Any(artist => artist.Id != Editing?.Id && string.Equals(artist.Name.Trim(), Name.Trim(), StringComparison.OrdinalIgnoreCase))
        ? L["ArtistNameDuplicate"].Value : null;
    }
  }
  private string? ColorError => validate && !ArtistColors.IsValid(Color) ? L["CalendarInvalidColor"].Value : null;
  private string? GenreError => validate && SelectedGenres.Count == 0 ? L["ArtistGenreRequired"].Value : null;

  private string GenresOf(CatalogArtist a) => string.Join(", ", Genres.Where(g => a.GenreIds.Contains(g.Id)).Select(g => g.Name));

  protected override Task OnInitializedAsync() => Run(Load);

  private async Task Load()
  {
    Artists = await Api.GetAsync<CatalogArtist[]>(Venue.Path("artists"));
    Genres = await Api.GetAsync<GenreOption[]>(Venue.Path("artists/genres"));
    ApplyFilters();
  }

  private void ApplyFilters()
  {
    var query = Search.Trim();
    Filtered = Artists.Where(artist =>
      artist.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
      && (GenreFilter == null || artist.GenreIds.Contains(GenreFilter.Value))).ToArray();
  }

  private void FilterArtists()
  {
    table?.GoToFirstPage();
    ApplyFilters();
  }

  private void OpenEditor(CatalogArtist? artist)
  {
    ClearFeedback();
    Editing = artist;
    Name = artist?.Name ?? "";
    Color = artist is null ? ArtistColors.Palette[Artists.Length % ArtistColors.Palette.Count] : ArtistColors.For(artist.Id, artist.Color);
    validate = false;

    ClearImage();
    AddingGenre = false;
    NewGenreName = "";
    ArtistType = artist?.IsBand == true ? "band" : "solo";
    SelectedGenres = artist?.GenreIds.ToList() ?? [];
    EditorOpen = true;
    showDialogAfterRender = true;
  }

  protected override async Task OnAfterRenderAsync(bool firstRender)
  {
    if (openDeleteAfterRender)
    {
      openDeleteAfterRender = false;
      await Js.InvokeVoidAsync("cozyDialog.open", deleteDialog);
    }

    if (showDialogAfterRender)
    {
      showDialogAfterRender = false;
      await Js.InvokeVoidAsync("cozyDialog.open", editor);
    }
    if (openGenreAfterRender)
    {
      openGenreAfterRender = false;
      await Js.InvokeVoidAsync("cozyDialog.open", genreDialog);
    }
  }

  private void ConfirmDelete(CatalogArtist artist)
  {
    ClearFeedback();
    deleting = artist;
    openDeleteAfterRender = true;
  }

  private async Task CloseDelete()
  {
    await Js.InvokeVoidAsync("cozyDialog.close", deleteDialog);
    deleting = null;
    ClearFeedback();
  }

  private async Task Delete()
  {
    if (deleting is not { } artist || Busy)
    {
      return;
    }

    await Change(HttpMethod.Delete, $"artists/{artist.Id}?version={artist.Version}", null, L["ArtistDeleted"], async () =>
    {
      await Load();
      await CloseDelete();
    });
  }

  private async Task CloseEditor()
  {
    await Js.InvokeVoidAsync("cozyDialog.close", editor);
    EditorOpen = false;
    ClearFeedback();
  }

  private void SelectImage(InputFileChangeEventArgs args)
  {
    var file = args.File;
    fileSelectionId = Guid.NewGuid();
    SelectedFileName = file.Name;
    FileError = file.Size is <= 0 or > ArtistImageUpload.MaxBytes ? L["ImageTooLarge"].Value : null;
    if (FileError == null && Path.GetExtension(file.Name).ToLowerInvariant() is not (".jpg" or ".jpeg" or ".png"))
    {
      FileError = L["ImageInvalid"];
    }

    selectedFile = FileError == null ? file : null;
  }

  private void ClearImage()
  {
    fileInputKey = Guid.NewGuid();
    selectedFile = null;
    SelectedFileName = null;
    FileError = null;
  }

  private void OpenGenreEditor()
  {
    ClearFeedback();
    NewGenreName = "";
    validateGenre = false;
    AddingGenre = openGenreAfterRender = true;
  }

  private async Task CloseGenreEditor()
  {
    await Js.InvokeVoidAsync("cozyDialog.close", genreDialog);
    AddingGenre = false;
    ClearFeedback();
  }

  private async Task CreateGenre()
  {
    validateGenre = true;
    if (!AddingGenre || GenreNameError != null)
    {
      return;
    }

    var name = NewGenreName!.Trim();

    await Run(async () =>
    {
      var genre = await Api.SendAsync<GenreOption>(HttpMethod.Post, Venue.Path("artists/genres"), new AddGenre(name));
      if (!Genres.Any(item => item.Id == genre.Id))
      {
        Genres = [.. Genres, genre];
      }

      if (!SelectedGenres.Contains(genre.Id))
      {
        SelectedGenres = [.. SelectedGenres, genre.Id];
      }

      await CloseGenreEditor();
    });
  }

  private async Task Save()
  {
    validate = true;
    if (Busy || AddingGenre || NameError != null || ColorError != null || GenreError != null || FileError != null)
    {
      return;
    }

    var details = new ArtistDetails(Name.Trim(), ArtistType == "band", Editing?.ImageUrl, SelectedGenres, Editing?.Version ?? 0, Color);
    var method = Editing == null ? HttpMethod.Post : HttpMethod.Put;
    var path = Editing == null ? "artists" : $"artists/{Editing.Id}";
    async Task Refresh()
    {
      await Load();
      await CloseEditor();
    }

    if (selectedFile is not { } file)
    {
      await Change(method, path, details, L["ArtistSaved"], Refresh);
      return;
    }

    await Change(method, path, new { details, fileSelectionId }, L["ArtistSaved"], Refresh, async key =>
    {
      try
      {
        using var form = new MultipartFormDataContent();
        form.Add(JsonContent.Create(details), "details");
        var extension = Path.GetExtension(file.Name).ToLowerInvariant();
        form.Add(new StreamContent(file.OpenReadStream(ArtistImageUpload.MaxBytes)), "image", $"artist{extension}");
        await Api.SendAsync<MutationResult>(method, Venue.Path(path), form, key.ToString());
      }
      catch (IOException)
      {
        throw new ClubApiException(System.Net.HttpStatusCode.BadRequest, L["ImageUploadFailed"]);
      }
    });
  }
}
