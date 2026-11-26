namespace Cozy.Club.Web.Components.Pages.Inventory;

using Cozy.Contracts.Features.Promotions;
using Cozy.Contracts.Features.Bookings;
using Cozy.Club.Web.Components.UI.Forms;
using System.Globalization;

public partial class InventoryEditor
{
  private InventoryItem[] Items = [];
  private InventoryItem? Current;
  private string TableCode = "";
  private string Zone = "";
  private int Capacity;
  private decimal Price;
  private string? Gig;
  private DateTime StartsAt, EndsAt;
  private bool OnSale, HasSalesWindow;
  private DateTime SaleFrom, SaleUntil;
  private decimal Deposit;
  private string? Basis, Arrivals;
  private CozySelectOption[] PriceOptions => [new("MinimumSpend", L["BkMinimum"]), new("FixedPackage", L["BkPackage"])];

  protected override async Task LoadAsync()
  {
    Items = await Api.GetAsync<InventoryItem[]>(Venue.Path("inventory"));
    if (Items.FirstOrDefault(x => x.Id == Current?.Id) is { } item)
    {
      Edit(item);
    }
    else
    {
      NewSession();
    }
  }

  private void NewSession()
  {
    Current = null;
    TableCode = Zone = "";
    Capacity = 4;
    Price = 0;
    StartsAt = Venue.Local(DateTimeOffset.UtcNow).Date.AddHours(18);
    EndsAt = StartsAt.AddHours(6);
    Gig = null;
    OnSale = true;
  }

  private void Edit(InventoryItem item)
  {
    Current = item;
    var data = item.Details;
    TableCode = data.TableCode;
    Zone = data.Zone;
    Capacity = data.Capacity;
    Price = data.Price;
    StartsAt = Venue.Local(data.StartsAt);
    EndsAt = Venue.Local(data.EndsAt);
    Gig = data.GigId?.ToString();
    OnSale = data.OnSale;
    Deposit = data.Deposit ?? 0;
    Basis = data.Basis?.ToString();
    HasSalesWindow = data.SaleFrom != null || data.SaleUntil != null;
    SaleFrom = Venue.Local(data.SaleFrom ?? DateTimeOffset.UtcNow);
    SaleUntil = Venue.Local(data.SaleUntil ?? data.EndsAt);
    Arrivals = string.Join(", ", (data.AllowedArrivals ?? []).Select(t => t.ToString("HH:mm", CultureInfo.InvariantCulture)));
  }

  private Task SaveAsync() => RunAsync(async () =>
  {
    if (EndsAt <= StartsAt)
    {
      throw new ArgumentException("เวลาสิ้นสุดต้องหลังเวลาเริ่ม");
    }

    var input = new InventoryInput(TableCode.Trim(), Zone.Trim(), Capacity, Price,
      Venue.Instant(StartsAt), Venue.Instant(EndsAt), OnSale, ParseGig(Gig), Current?.Details.Version ?? 0);
    if (Current?.Details is { ServiceDate: not null } night)
    {
      var times = new List<TimeOnly>();
      foreach (var token in (Arrivals ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
      {
        if (!TimeOnly.TryParseExact(token, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
          throw new ArgumentException(L["BkArrivalFormat"]);
        }
        times.Add(time);
      }
      input = input with
      {
        TableId = night.TableId,
        ServiceDate = night.ServiceDate,
        PlanRevisionId = night.PlanRevisionId,
        Basis = Enum.Parse<BookingPriceBasis>(Basis!),
        Deposit = Deposit,
        AllowedArrivals = times.Count == 0 ? null : times.ToArray(),
        SaleFrom = HasSalesWindow ? Venue.Instant(SaleFrom) : null,
        SaleUntil = HasSalesWindow ? Venue.Instant(SaleUntil) : null
      };
    }
    string path = Current is null ? "inventory" : $"inventory/{Current.Id}";
    Current = await Api.SendAsync<InventoryItem>(Current is null ? HttpMethod.Post : HttpMethod.Put, Venue.Path(path), input);
    await LoadAsync();
  }, "บันทึกรอบขายแล้ว");
}
