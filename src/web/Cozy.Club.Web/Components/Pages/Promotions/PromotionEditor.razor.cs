namespace Cozy.Club.Web.Components.Pages.Promotions;

using Cozy.Contracts.Club;
using Cozy.Contracts.Features.Bookings;
using Cozy.Club.Web.Components.UI.Forms;
using Cozy.Contracts.Features.Promotions;

public partial class PromotionEditor
{
  private PromotionItem[] Templates = [];
  private InventoryItem[] Inventory = [];
  private TicketOption[] Tickets = [];
  private SponsorOption[] Sponsors = [];
  private PromotionItem? Current;
  private string Name = "", Description = "", Terms = "", Sponsor = "Venue";
  private string? Zone, Table, Gig;
  private Guid? Ticket;
  private OfferKind Kind;
  private decimal Amount;
  private int? Quota;
  private int PerAccount;
  private bool Stackable, LimitArrival;
  private string? Pricing, Includes;
  private decimal BasisAmount, Deposit;
  private int PartyLimit;
  private TimeOnly Deadline;
  private HashSet<Guid> Eligible = [];
  private CozySelectOption[] PricingChoices => [new("", L["BkStandard"]), new("MinimumSpend", L["BkMinimum"]), new("FixedPackage", L["BkPackage"])];
  private void SelectTable(Guid table, bool value)
  {
    if (value) { Eligible.Add(table); } else { Eligible.Remove(table); }
  }
  private DateTime ClaimFrom, ClaimUntil, UseFrom, UseUntil;

  protected override async Task LoadAsync()
  {
    var templates = Api.GetAsync<PromotionItem[]>(Venue.Path("promotions"));
    var sponsors = Api.GetAsync<SponsorOption[]>(Venue.Path("promotions/sponsors"));
    var tickets = Api.GetAsync<TicketOption[]>(Venue.Path("inventory/ticket-types"));
    var inventory = Venue.Has(ClubPermission.InventoryManage)
      ? Api.GetAsync<InventoryItem[]>(Venue.Path("inventory")) : Task.FromResult<InventoryItem[]>([]);
    await Task.WhenAll(templates, sponsors, tickets, inventory);
    Templates = await templates;
    Sponsors = await sponsors;
    Tickets = await tickets;
    Inventory = await inventory;
    if (Templates.FirstOrDefault(t => t.Id == Current?.Id) is { } template)
    {
      Edit(template);
    }
    else
    {
      NewTemplate();
    }
  }

  private void NewTemplate()
  {
    Current = null;
    Pricing = Includes = "";
    BasisAmount = Deposit = 0;
    PartyLimit = 6;
    LimitArrival = false;
    Eligible.Clear();
    Name = Description = Terms = "";
    Sponsor = "Venue";
    Zone = Table = Gig = null;
    Ticket = null;
    Kind = OfferKind.Amount;
    Amount = 0;
    Quota = PerAccount = 1;
    Stackable = false;
    ClaimFrom = Venue.Local(DateTimeOffset.UtcNow);
    ClaimUntil = ClaimFrom.AddHours(2);
    UseFrom = ClaimFrom;
    UseUntil = ClaimUntil.AddHours(2);
  }

  private void Edit(PromotionItem item)
  {
    Current = item;
    var p = item.Details;
    Pricing = p.Basis?.ToString() ?? "";
    BasisAmount = p.BasisAmount ?? 0;
    Deposit = p.Deposit ?? 0;
    Includes = string.Join("\n", p.Inclusions ?? []);
    PartyLimit = p.MaxPartySize ?? 0;
    LimitArrival = p.ArrivalBy.HasValue;
    Deadline = p.ArrivalBy ?? new TimeOnly(22, 0);
    Eligible = (p.EligibleTableIds ?? []).ToHashSet();
    Name = p.Name;
    Description = p.Description;
    Terms = p.Terms;
    Sponsor = p.Sponsor;
    Zone = p.Zone;
    Table = p.TableCode;
    Gig = p.GigId?.ToString();
    Ticket = p.TicketTypeId;
    Kind = p.Kind;
    Amount = p.Value;
    Quota = p.Quota;
    PerAccount = p.PerAccount;
    Stackable = p.Stackable;
    ClaimFrom = Venue.Local(p.ClaimFrom);
    ClaimUntil = Venue.Local(p.ClaimUntil);
    UseFrom = Venue.Local(p.UseFrom);
    UseUntil = Venue.Local(p.UseUntil);
  }

  private Task SaveAsync() => RunAsync(async () =>
  {
    if (ClaimUntil <= ClaimFrom || UseUntil <= UseFrom)
    {
      throw new ArgumentException("ตรวจช่วงเวลารับและใช้สิทธิ์ เวลาสิ้นสุดต้องหลังเวลาเริ่ม");
    }

    var input = new PromotionInput(Name.Trim(), Description.Trim(), Kind, Kind == OfferKind.Benefit ? 0 : Amount,
      Terms.Trim(), Sponsor, Venue.Instant(ClaimFrom), Venue.Instant(ClaimUntil), Venue.Instant(UseFrom),
      Venue.Instant(UseUntil), Quota, PerAccount, Ticket is null ? Optional(Zone) : null,
      Ticket is null ? Optional(Table) : null, ParseGig(Gig), Ticket, Stackable, Current?.Details.Version ?? 0);
    if (Ticket == null && Enum.TryParse<BookingPriceBasis>(Pricing, out var basis))
    {
      input = input with
      {
        Basis = basis,
        BasisAmount = BasisAmount,
        Deposit = Deposit,
        MaxPartySize = PartyLimit == 0 ? null : PartyLimit,
        ArrivalBy = LimitArrival ? Deadline : null,
        EligibleTableIds = Eligible.Count == 0 ? null : Eligible.Order().ToArray(),
        Inclusions = (Includes ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
      };
    }
    var path = Current is null ? "promotions" : $"promotions/{Current.Id}";
    Current = await Api.SendAsync<PromotionItem>(Current is null ? HttpMethod.Post : HttpMethod.Put, Venue.Path(path), input);
    await LoadAsync();
  }, "บันทึกโปรโมชั่นแล้ว");

  private string OfferLink(PromotionItem item) =>
    $"/studio/flash-deals?venue={Venue.Id}&template={item.Id}&format=regular";

  private static string? Optional(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
