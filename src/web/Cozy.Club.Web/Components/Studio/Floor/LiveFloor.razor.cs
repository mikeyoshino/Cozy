namespace Cozy.Club.Web.Components.Studio.Floor;

using Cozy.Contracts.Club;
using Cozy.Contracts.Features.Promotions;
using Cozy.Contracts.Features.Gigs;
using Microsoft.AspNetCore.Components;
using Cozy.Club.Web.Components.UI.Forms;

public partial class LiveFloor
{
  [Inject] private ClubApiClient Api { get; set; } = default!;
  [Parameter, EditorRequired] public StudioVenue Venue { get; set; } = default!;
  [Parameter, EditorRequired] public FloorPlanDetails[] Plans { get; set; } = [];
  [Parameter] public FloorPlanDetails? Plan { get; set; }
  [Parameter] public EventCallback<Guid> OnSelect { get; set; }
  [Parameter] public EventCallback OnCreate { get; set; }
  [Parameter] public EventCallback<FloorPlanDetails> OnEdit { get; set; }

  private readonly CancellationTokenSource lifetime = new();
  private Dictionary<string, InventoryItem> sessions = new(StringComparer.OrdinalIgnoreCase);
  private Guid? lastPlan;
  private FloorTable? selected;
  private string zone = "";
  private int zoom = 100;
  private bool known;
  private bool loading;
  private string? failure;
  private Task? polling;
  private CalendarPerformance? tonight;
  private bool calendarLoaded;
  private IEnumerable<FloorTable> Tables => (Plan?.Tables ?? []).Where(item => item.IsTable);
  private IEnumerable<string> Zones => Tables.Select(item => Session(item)?.Details.Zone)
    .OfType<string>().Distinct().Order();
  private CozySelectOption[] ZoneOptions => [new("", L["LiveAllZones"]), .. Zones.Select(z => new CozySelectOption(z, z))];
  private CozySelectOption[] PlanOptions => Plans.Select(p => new CozySelectOption(p.Id.ToString(), p.Name)).ToArray();

  protected override void OnParametersSet()
  {
    if (lastPlan != Plan?.Id)
    {
      lastPlan = Plan?.Id;
      selected = null;
      zone = "";
      zoom = 100;
    }
  }

  protected override async Task OnInitializedAsync()
  {
    await Task.WhenAll(RefreshAsync(), LoadStageAsync());
    if (!lifetime.IsCancellationRequested)
    {
      polling = PollAsync(lifetime.Token);
    }
  }

  private async Task LoadStageAsync()
  {
    if (!Venue.Has(ClubPermission.ScheduleView))
    {
      return;
    }

    var local = Venue.Local(DateTimeOffset.UtcNow);
    var night = DateOnly.FromDateTime(local.AddHours(-4));
    var path = FormattableString.Invariant($"performances?from={night:yyyy-MM-dd}&to={night:yyyy-MM-dd}");
    try
    {
      var calendar = await Api.GetAsync<CalendarView>(Venue.Path(path), lifetime.Token);
      tonight = calendar.Performances.Where(show => show.Status == "Published"
          && night.AddDays((show.StartsNextDay ? 1 : 0) + (show.EndsNextDay ? 1 : 0)).ToDateTime(show.EndsAt) > local)
        .OrderBy(show => show.StartsNextDay).ThenBy(show => show.StartsAt).FirstOrDefault();
      calendarLoaded = true;
    }
    catch (ClubApiException)
    {
      // The calendar link remains available when the schedule cannot be loaded.
    }
    catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
    {
    }
  }

  private async Task PollAsync(CancellationToken ct)
  {
    using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
    try
    {
      while (await timer.WaitForNextTickAsync(ct))
      {
        await InvokeAsync(async () =>
        {
          await RefreshAsync();
          if (!ct.IsCancellationRequested)
          {
            StateHasChanged();
          }
        });
      }
    }
    catch (OperationCanceledException) when (ct.IsCancellationRequested)
    {
      // The user has left the live floor.
    }
  }

  private async Task RefreshAsync()
  {
    if (loading || lifetime.IsCancellationRequested || Plans.Length == 0)
    {
      return;
    }

    loading = true;
    try
    {
      var rows = await Api.GetAsync<InventoryItem[]>(Venue.Path("inventory?currentOnly=true"), lifetime.Token);
      sessions = rows.ToDictionary(row => row.Details.TableCode, StringComparer.OrdinalIgnoreCase);
      known = true;
      failure = null;
      if (!Zones.Contains(zone))
      {
        zone = "";
      }
    }
    catch (ClubApiException ex)
    {
      known = false;
      sessions.Clear();
      failure = ex.Message;
    }
    catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
    {
    }
    finally
    {
      loading = false;
    }
  }

  private InventoryItem? Session(FloorTable item) => item.IsTable ? sessions.GetValueOrDefault(item.Label.Trim()) : null;
  private int Seats(FloorTable item) => Session(item)?.Details.Capacity ?? (item.Kind == "sofa" ? 6 : 4);
  private string Status(FloorTable item)
  {
    if (!known)
    {
      return "LiveUnknown";
    }

    return Session(item) switch
    {
      { Reserved: true } => "LiveReserved",
      { Available: true } => "LiveFree",
      _ => "LiveClosed"
    };
  }

  private string Count(string status) => known || !Tables.Any() ? Tables.Count(t => Status(t) == status).ToString() : "—";
  private bool Visible(FloorTable item) => !item.IsTable || zone.Length == 0 || Session(item)?.Details.Zone == zone;
  private Task Manage() => Plan is null ? OnCreate.InvokeAsync() : OnEdit.InvokeAsync(Plan);
  private Task ChoosePlan(string? value) => Guid.TryParse(value, out var id) ? OnSelect.InvokeAsync(id) : Task.CompletedTask;
  private void ChooseZone(string? value)
  {
    zone = value ?? "";
    if (selected is not null && !Visible(selected))
    {
      selected = null;
    }
  }

  private void SelectWithKey(FloorTable item, string key)
  {
    if (key is "Enter" or " ")
    {
      SelectTable(item);
    }
  }

  private void SelectTable(FloorTable item)
  {
    if (Visible(item))
    {
      selected = item;
    }
  }

  public async ValueTask DisposeAsync()
  {
    await lifetime.CancelAsync();
    if (polling is not null)
    {
      await polling;
    }

    lifetime.Dispose();
  }
}
