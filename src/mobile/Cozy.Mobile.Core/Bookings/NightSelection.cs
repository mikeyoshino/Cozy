namespace Cozy.Mobile.Core.Bookings;

using Cozy.Contracts.Features.Bookings;
using Cozy.Contracts.Features.Promotions;

/// <summary>Selection belongs to one venue and service night. Inventory refreshes retain only saleable choices.</summary>
public sealed class NightSelection(Guid venueId)
{
  private readonly Dictionary<Guid, int> _quantities = [];
  private Guid? _tableId;
  private Guid? _dealId;
  private Guid? _gigId;
  private BookingOptions? _nightOptions;

  public DateOnly? Date { get; private set; }
  public int Party { get; private set; } = 4;
  public BookingProductKind Kind { get; private set; }
  public BookingOptions? Options { get; private set; }
  public BookingTableOption? Table => Options?.Tables.FirstOrDefault(x => x.TableId == _tableId);
  public BookingDealOption? Deal => Options?.Deals.FirstOrDefault(x => x.DealId == _dealId);
  public BookingEventOption? Event => Options?.Events.FirstOrDefault(x => x.GigId == _gigId);
  public DateTimeOffset? Arrival { get; private set; }
  public IReadOnlyDictionary<Guid, int> Quantities => _quantities;
  private BookingDealSession? DealSession => Deal?.Sessions.FirstOrDefault(x => x.SessionId == Table?.SessionId);
  public DateTimeOffset[] Arrivals => (Kind == BookingProductKind.Deal ? DealSession?.ArrivalInstants : Table?.ArrivalInstants) ?? [];

  public BookingMoney? Money
  {
    get
    {
      if (Options?.State != BookingDayState.Open)
      {
        return null;
      }

      if (Kind == BookingProductKind.Tickets)
      {
        if (_quantities.Count == 0 || Event is null)
        {
          return null;
        }

        var total = Event.Tiers.Sum(t => t.UnitPrice * _quantities.GetValueOrDefault(t.TicketTypeId));
        return new("THB", BookingPriceBasis.Admission, total, 0, 0, total, 0);
      }
      if (Table is null || !CanSelect(Table) || Arrival is null)
      {
        return null;
      }

      return Kind == BookingProductKind.Deal ? DealSession?.Money : Table.Money;
    }
  }
  public bool CanReview => Money is not null;

  public void SelectDate(DateOnly date)
  {
    if (Date == date)
    {
      return;
    }

    Date = date;
    _nightOptions = null;
    Options = null;
    ClearChoices();
  }

  public bool ChangeParty(int party)
  {
    if (_nightOptions is null || party == Party || party < 1 || party > _nightOptions.PartyLimit)
    {
      return false;
    }
    Party = party;
    return Apply(_nightOptions);
  }

  public void SelectKind(BookingProductKind kind)
  {
    if (Kind == kind)
    {
      return;
    }

    Kind = kind;
    ClearChoices();
    _gigId = Options?.Events.FirstOrDefault()?.GigId;
  }

  private void ClearChoices()
  {
    _tableId = _dealId = _gigId = null;
    Arrival = null;
    _quantities.Clear();
  }

  public bool Apply(BookingOptions options)
  {
    if (options.VenueId != venueId || options.ServiceDate != Date)
    {
      return false;
    }

    _nightOptions = options;
    Party = Math.Clamp(Party, 1, Math.Max(1, options.PartyLimit));
    var sessions = options.Tables.Where(t => t.Capacity >= Party && t.SessionId.HasValue)
      .Select(t => t.SessionId!.Value).ToHashSet();
    Options = options with
    {
      Deals = options.Deals.Select(deal =>
      {
        var fitting = deal.MaxPartySize < Party ? [] : deal.Sessions.Where(s => sessions.Contains(s.SessionId)).ToArray();
        return deal with { Sessions = fitting, Reason = fitting.Length == 0 ? deal.Reason ?? "PartyTooLarge" : deal.Reason };
      }).ToArray()
    };
    var removed = false;
    if (_dealId.HasValue && (Deal is null || Deal.Remaining == 0 || Deal.Sessions.Length == 0))
    {
      _dealId = null;
      removed = true;
    }
    if (_tableId.HasValue && (Table is null || !CanSelect(Table)))
    {
      _tableId = null;
      Arrival = null;
      removed = true;
    }
    if (Arrival.HasValue && !Arrivals.Contains(Arrival.Value))
    {
      Arrival = null;
      removed = true;
    }
    if (Event is null)
    {
      _gigId = options.Events.FirstOrDefault()?.GigId;
      removed |= _quantities.Count > 0;
      _quantities.Clear();
    }
    foreach (var (id, quantity) in _quantities.ToArray())
    {
      var tier = Event?.Tiers.FirstOrDefault(x => x.TicketTypeId == id);
      if (options.State != BookingDayState.Open || tier is null || quantity > Limit(tier))
      {
        _quantities.Remove(id);
        removed = true;
      }
    }
    return removed;
  }

  public bool CanSelect(BookingTableOption table) =>
    Options?.State == BookingDayState.Open && table.SessionId.HasValue && table.Capacity >= Party &&
    (Kind == BookingProductKind.Deal
      ? Deal is { Remaining: not 0 } deal && !(deal.MaxPartySize < Party) &&
        deal.Sessions.Any(s => s.SessionId == table.SessionId && s.ArrivalInstants.Length > 0)
      : table.Eligible && table.Money is not null && table.SelectionVersion is not null && table.ArrivalInstants.Length > 0);

  public void SelectTable(Guid id)
  {
    if (Options?.Tables.FirstOrDefault(x => x.TableId == id) is not { } table || !CanSelect(table))
    {
      return;
    }

    _tableId = id;
    Arrival = Arrivals.Contains(Arrival.GetValueOrDefault()) ? Arrival : Arrivals.First();
  }

  public void SelectArrival(DateTimeOffset arrival)
  {
    if (Arrivals.Contains(arrival))
    {
      Arrival = arrival;
    }
  }

  public void SelectDeal(Guid id)
  {
    if (_dealId == id)
    {
      return;
    }

    _dealId = id;
    _tableId = null;
    Arrival = null;
  }

  public void SelectEvent(Guid id)
  {
    if (_gigId == id)
    {
      return;
    }

    _gigId = id;
    _quantities.Clear();
  }

  public static int Limit(BookingTicketTier tier) => tier.Eligible ? Math.Min(tier.CapacityRemaining, tier.MaxPerBooking) : 0;
  public void SetQuantity(Guid id, int quantity)
  {
    var tier = Event?.Tiers.FirstOrDefault(x => x.TicketTypeId == id);
    if (tier is null || quantity < 0 || quantity > Limit(tier))
    {
      return;
    }

    if (quantity == 0)
    {
      _quantities.Remove(id);
    }
    else
    {
      _quantities[id] = quantity;
    }
  }

  public HoldInput CreateRequest()
  {
    if (!CanReview)
    {
      throw new InvalidOperationException("Select available inventory before requesting a hold.");
    }

    if (Kind == BookingProductKind.Tickets)
    {
      var lines = Event!.Tiers.Where(t => _quantities.ContainsKey(t.TicketTypeId)).OrderBy(t => t.TicketTypeId)
        .Select(t => new BookingTicketLineInput(t.TicketTypeId, _quantities[t.TicketTypeId], t.SelectionVersion)).ToArray();
      return new(venueId, null, null, Guid.NewGuid(), ServiceDate: Date, ProductKind: Kind, GigId: Event.GigId, TicketLines: lines);
    }
    return new(venueId, _dealId, null, Guid.NewGuid(), ServiceDate: Date, ProductKind: Kind, PartySize: Party,
      SessionId: Table!.SessionId, ArrivalAt: Arrival, SelectionVersion: DealSession?.SelectionVersion ?? Table.SelectionVersion);
  }
}
