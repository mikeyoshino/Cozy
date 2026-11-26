namespace Cozy.Club.Web.Components.Pages.Bookings;

using System.Globalization;
using System.Net;
using System.Text.Json;
using Cozy.Club.Web.Components.UI.Forms;
using Cozy.Contracts.Club;
using Cozy.Contracts.Features.Bookings;

public partial class NightSalesPanel
{
  private sealed class TableRow(Guid id, string label)
  {
    public Guid Id { get; } = id;
    public string Label { get; } = label;
    public string? Zone { get; set; } = "Main";
    public bool Enabled { get; set; } = true;
    public int Capacity { get; set; } = 4;
    public string? Basis { get; set; } = nameof(BookingPriceBasis.MinimumSpend);
    public decimal Minimum { get; set; }
    public decimal Deposit { get; set; }
  }

  private CozySelectOption[] PriceChoices => [new("MinimumSpend", L["BkMinimum"]), new("FixedPackage", L["BkPackage"])];
  private FloorPlanDetails[] Plans = [];
  private IReadOnlyList<CozySelectOption> PlanChoices => Plans.Select(x => new CozySelectOption(x.Id.ToString(), x.Name)).ToArray();
  private FloorPlanDetails? Plan => Plans.FirstOrDefault(x => x.Id.ToString() == PlanId);
  private string? PlanId;
  private List<TableRow> Tables = [];
  private static readonly DayOfWeek[] Days = Enum.GetValues<DayOfWeek>();
  private readonly HashSet<DayOfWeek> SelectedDays = [.. Days];
  private DateOnly From, To, NightDate;
  private int NightVersion;
  private bool SellTables = true, SellTickets, SellDeals, Published;
  private InventoryGenerationResult? Result;
  private GenerateInventory? Previewed;

  protected override async Task LoadAsync()
  {
    Plans = await Api.GetAsync<FloorPlanDetails[]>(Venue.Path("floor-plans"));
    if (NightDate == default)
    {
      From = To = NightDate = DateOnly.FromDateTime(Venue.Local(DateTimeOffset.UtcNow).AddHours(-4));
    }
    PickPlan(PlanId ?? Plans.FirstOrDefault()?.Id.ToString());
    await ReadNight(NightDate);
  }

  private Guid? PublishedRevision;

  private void PickPlan(string? id)
  {
    PlanId = id;
    PublishedRevision = null;
    Tables = Plan?.Tables.Where(x => x.IsTable && x.TableId.HasValue)
      .Select(x => new TableRow(x.TableId!.Value, x.Label)).ToList() ?? [];
    Result = null;
    Previewed = null;
  }

  private static string DayName(DayOfWeek day) => CultureInfo.CurrentUICulture.DateTimeFormat.GetAbbreviatedDayName(day);
  private void SelectDay(DayOfWeek day, bool enabled)
  {
    if (enabled)
    {
      SelectedDays.Add(day);
    }
    else
    {
      SelectedDays.Remove(day);
    }
  }

  private GenerateInventory Input(Guid key, bool preview)
  {
    if (Plan?.PlanRevisionId is not { } revision)
    {
      throw new ArgumentException(L["BkSaveFloor"]);
    }
    return new(key, revision, From, To, SelectedDays.Order().ToArray(), Tables.Where(t => t.Enabled)
      .Select(t => new NightTableDefault(t.Id, t.Zone?.Trim() ?? "", t.Capacity, Enum.Parse<BookingPriceBasis>(t.Basis!),
        t.Minimum, t.Deposit)).ToArray(), preview);
  }

  private Task Preview() => RunAsync(async () =>
  {
    Previewed = null;
    var input = Input(Guid.NewGuid(), true);
    Result = await Api.SendAsync<InventoryGenerationResult>(HttpMethod.Post, Venue.Path("inventory/generate"), input);
    Previewed = input;
  });

  private Task Generate() => RunAsync(async () =>
  {
    if (Previewed is null || JsonSerializer.Serialize(Previewed) != JsonSerializer.Serialize(Input(Previewed.RequestKey, true)))
    {
      throw new ArgumentException(L["BkPreviewChanges"]);
    }
    Result = await Api.SendAsync<InventoryGenerationResult>(HttpMethod.Post, Venue.Path("inventory/generate"), Previewed with { Preview = false });
    Previewed = null;
  }, L["BkSaved"]);

  private Task SelectNight(DateOnly date) => RunAsync(() => ReadNight(date));
  private async Task ReadNight(DateOnly date)
  {
    BookingNight night;
    try
    {
      night = await Api.GetAsync<BookingNight>(Venue.Path($"booking-nights/{ServiceDateKey(date)}"));
    }
    catch (ClubApiException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
    {
      night = new(0, false, null, [BookingProductKind.Table]);
    }
    NightDate = date;
    NightVersion = night.Version;
    Published = night.Published;
    SellTables = night.EnabledProducts.Contains(BookingProductKind.Table);
    SellDeals = night.EnabledProducts.Contains(BookingProductKind.Deal);
    SellTickets = night.EnabledProducts.Contains(BookingProductKind.Tickets);
    if (night.PlanRevisionId is { } revision && Plans.FirstOrDefault(p => p.PlanRevisionId == revision) is { } plan && PlanId != plan.Id.ToString())
    {
      PickPlan(plan.Id.ToString());
    }
    PublishedRevision = night.PlanRevisionId;
  }

  private Task Publish() => RunAsync(async () =>
  {
    List<BookingProductKind> kinds = [];
    if (SellTables) { kinds.Add(BookingProductKind.Table); }
    if (SellDeals) { kinds.Add(BookingProductKind.Deal); }
    if (SellTickets) { kinds.Add(BookingProductKind.Tickets); }
    var night = new BookingNight(NightVersion, Published, SellTables || SellDeals ? PublishedRevision ?? Plan?.PlanRevisionId : null, kinds.ToArray());
    var saved = await Api.SendAsync<BookingNight>(HttpMethod.Put, Venue.Path($"booking-nights/{ServiceDateKey(NightDate)}"), night);
    NightVersion = saved.Version;
  }, L["BkSaved"]);
}
