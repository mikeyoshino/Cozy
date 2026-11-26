namespace Cozy.Infrastructure.Features.Promotions;

using System.Security.Cryptography;
using System.Text;
using Cozy.Contracts.Club;
using Cozy.Contracts.Features.Bookings;
using Cozy.Contracts.Features.Promotions;
using Cozy.Domain.Features.Promotions;
using Cozy.Infrastructure.Features.Venues;

public sealed partial class CommerceService
{
  private static bool ValidAmount(decimal value) => value is >= 0 and <= 99999999m && decimal.Round(value, 2) == value;
  private static void ValidateTableDefault(NightTableDefault item)
  {
    Check(item.TableId != Guid.Empty && FloorPlanDetails.ValidName(item.Zone, 100) && item.Capacity is > 0 and <= 1000,
      "tableDefaults", "Provide a table, zone and valid capacity.");
    Check(item.Basis is BookingPriceBasis.MinimumSpend or BookingPriceBasis.FixedPackage && ValidAmount(item.BasisAmount) &&
      ValidAmount(item.Deposit) && item.Deposit <= item.BasisAmount, "deposit", "The deposit must be between zero and the configured minimum or package amount.");
    Check(item.AllowedArrivals == null || item.AllowedArrivals.Length is > 0 and <= 1440 &&
      item.AllowedArrivals.All(t => t.Ticks % TimeSpan.TicksPerMinute == 0) && item.AllowedArrivals.Distinct().Count() == item.AllowedArrivals.Length,
      "allowedArrivals", "Choose unique arrival times within the session.");
    Check(!item.SaleFrom.HasValue || !item.SaleUntil.HasValue || item.SaleFrom < item.SaleUntil, "saleUntil", "Sales must end after they open.");
  }

  private static bool ArrivalsWithin(NightTableDefault item, DateOnly date, string zone, DateTimeOffset start, DateTimeOffset end)
  {
    return (item.SaleFrom == null || item.SaleFrom < end) && (item.AllowedArrivals == null ||
      item.AllowedArrivals.All(t => NightInstant(date, t, zone) is var at && at >= start && at < end));
  }

  private static void ApplyNightFields(TableSession row, InventoryInput input)
  {
    row.ServiceDate = input.ServiceDate;
    row.PhysicalTableId = input.TableId;
    row.PlanRevisionId = input.PlanRevisionId;
    row.Basis = input.Basis?.ToString();
    row.Deposit = input.Deposit;
    row.AllowedArrivals = input.AllowedArrivals?.Order().ToArray();
    row.SaleFrom = input.SaleFrom?.ToUniversalTime();
    row.SaleUntil = input.SaleUntil?.ToUniversalTime();
  }

  private async Task ValidateNightInventory(Guid venue, Guid? id, InventoryInput input, TableSession row, CancellationToken ct)
  {
    if (input.ServiceDate == null)
    {
      Check(row.ServiceDate == null && input.PlanRevisionId == null && input.TableId == null && input.Basis == null &&
        input.Deposit == null && input.AllowedArrivals == null && input.SaleFrom == null && input.SaleUntil == null,
        "serviceDate", "Night-specific inventory requires a service date and floor revision.");
      var code = input.TableCode.Trim().ToUpperInvariant();
      var siteZone = await venueRepository.Query().Where(v => v.Id == new VenueId(venue)).Select(v => v.TimeZoneId).SingleAsync(ct);
      var first = PerformanceTime.ServiceDate(input.StartsAt, siteZone);
      var last = PerformanceTime.ServiceDate(input.EndsAt.AddTicks(-1), siteZone);
      var nightly = await tableSessionRepository.Query().Where(s => s.VenueId == venue && s.Id != id && s.PhysicalTableId.HasValue &&
        s.ServiceDate >= first && s.ServiceDate <= last).Select(s => new { s.PhysicalTableId, s.TableCode }).ToArrayAsync(ct);
      if (nightly.Length > 0)
      {
        var ids = nightly.Select(s => s.PhysicalTableId!.Value).Distinct().ToArray();
        var aliases = await commerceRepository.TableAliasesAsync(venue, ids, ct);
        Check(!nightly.Any(s => s.TableCode == code) && !aliases.Any(a => a.Code == code),
          "tableCode", "Nightly inventory already controls this table on the selected date.", 409);
      }
      return;
    }
    var date = input.ServiceDate.Value;
    Check(input.TableId != null && input.PlanRevisionId != null && input.Basis != null && input.Deposit != null,
      "serviceDate", "Provide a physical table, revision, price basis and deposit.");
    Check(id == null || row.ServiceDate == date && row.PhysicalTableId == input.TableId,
      "tableId", "The physical table and night are immutable once generated.", 409);
    var revision = Found(await Catalog<VenueFloorRevision>().FindAsync(r => r.VenueId == venue && r.Id == input.PlanRevisionId, ct));
    var table = Found(ReadJson<FloorTable[]>(revision.ObjectsJson).SingleOrDefault(t => t.IsTable && t.TableId == input.TableId));
    Check(string.Equals(table.Label.Trim(), input.TableCode.Trim(), StringComparison.OrdinalIgnoreCase), "tableCode", "Use the table code on the pinned layout.");
    var rule = new NightTableDefault(input.TableId!.Value, input.Zone, input.Capacity, input.Basis!.Value, input.Price,
      input.Deposit!.Value, input.AllowedArrivals, input.SaleFrom, input.SaleUntil);
    ValidateTableDefault(rule);
    var site = Found(await venueRepository.FindAsync(v => v.Id == new VenueId(venue), ct));
    Check(id.HasValue || await Catalog<VenuePhysicalTable>().Query().AnyAsync(t => t.VenueId == venue && t.Id == input.TableId && !t.Retired, ct),
      "tableId", "This physical table has been retired.");
    var rules = await Rules(venue, ct);
    var today = PerformanceTime.ServiceDate(Now, site.TimeZoneId);
    Check(date >= today && date < today.AddDays(rules.HorizonDays), "serviceDate", "Choose a service date inside the booking horizon.");
    var hours = EffectiveHours(rules, await DateOverride(venue, date, ct), date);
    Check(hours != null, "serviceDate", "This service night is closed.");
    var (start, end) = HoursRange(date, hours!, site.TimeZoneId);
    Check(input.StartsAt >= start && input.EndsAt <= end && ArrivalsWithin(rule, date, site.TimeZoneId, input.StartsAt, input.EndsAt),
      "allowedArrivals", "The session and its arrivals must be inside the open interval.");
    Check(!await tableSessionRepository.Query().AnyAsync(t => t.Id != id && t.VenueId == venue && t.ServiceDate == date &&
      t.PhysicalTableId == input.TableId, ct), "tableId", "A session already exists for this table and night.", 409);
    var boundary = PerformanceTime.Instant(date, new(4, 0), site.TimeZoneId);
    var next = PerformanceTime.Instant(date.AddDays(1), new(4, 0), site.TimeZoneId);
    var codes = (await commerceRepository.TableAliasesAsync(venue, [input.TableId.Value], ct)).Select(a => a.Code).ToArray();
    Check(!await tableSessionRepository.Query().AnyAsync(t => t.VenueId == venue && t.ServiceDate == null && codes.Contains(t.TableCode) &&
      t.StartsAt < next && t.EndsAt > boundary, ct), "tableId", "Legacy inventory already controls this table on the selected date.", 409);
  }

  public Task<InventoryGenerationResult> GenerateNightInventory(Guid venue, GenerateInventory input, CancellationToken ct)
    => input.Preview ? GenerateNightRows(venue, input, ct) : Write(venue, () => GenerateNightRows(venue, input, ct), ct);

  private async Task<InventoryGenerationResult> GenerateNightRows(Guid venue, GenerateInventory input, CancellationToken ct)
  {
    await Require(venue, ct, ClubPermission.InventoryManage);
    Check(input.Preview || input.RequestKey != Guid.Empty, "requestKey", "A generation request key is required.");
    Check(input.From <= input.To && input.To.DayNumber - input.From.DayNumber < 366 &&
      input.Weekdays is { Length: > 0 and <= 7 } && input.Weekdays.All(Enum.IsDefined) &&
      input.Weekdays.Distinct().Count() == input.Weekdays.Length, "from", "Choose a bounded date range and unique weekdays.");
    Check(input.TableDefaults is { Length: > 0 and <= FloorPlanDetails.ObjectLimit } &&
      input.TableDefaults.All(t => t != null) && input.TableDefaults.DistinctBy(t => t.TableId).Count() == input.TableDefaults.Length,
      "tableDefaults", "Configure each selected physical table once.");
    var receipts = Catalog<InventoryGenerationReceipt>();
    var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Json(input))));
    if (!input.Preview && await receipts.FindByKeyAsync([current.UserId, input.RequestKey], ct) is { } receipt)
    {
      Check(receipt.VenueId == venue && fingerprint == receipt.Fingerprint, "requestKey", "This key already identifies different generation settings.", 409);
      return ReadJson<InventoryGenerationResult>(receipt.ResultJson);
    }
    var revision = Found(await Catalog<VenueFloorRevision>().FindAsync(x => x.VenueId == venue && x.Id == input.PlanRevisionId, ct));
    var tables = ReadJson<FloorTable[]>(revision.ObjectsJson).Where(t => t.IsTable && t.TableId.HasValue).ToDictionary(t => t.TableId!.Value);
    var tableIds = tables.Keys.ToArray();
    var retired = await Catalog<VenuePhysicalTable>().Query().Where(t => t.VenueId == venue && t.Retired && tableIds.Contains(t.Id))
      .Select(t => t.Id).ToHashSetAsync(ct);
    foreach (var defaults in input.TableDefaults!)
    {
      ValidateTableDefault(defaults);
      Check(tables.ContainsKey(defaults.TableId), "tableId", "The table is absent from this floor revision.", 404);
    }

    var site = Found(await venueRepository.FindAsync(v => v.Id == new VenueId(venue), ct));
    var rules = await Rules(venue, ct);
    var today = PerformanceTime.ServiceDate(Now, site.TimeZoneId);
    Check(input.From >= today && input.To < today.AddDays(rules.HorizonDays), "to", "Choose service dates in the venue booking horizon.");
    var exceptions = await Catalog<BookingDateOverride>().Query().Where(x => x.VenueId == venue && x.ServiceDate >= input.From &&
      x.ServiceDate <= input.To).ToDictionaryAsync(x => x.ServiceDate, x => ReadJson<BookingException>(x.DetailsJson), ct);
    var start = NightInstant(input.From, new(4, 0), site.TimeZoneId);
    var end = NightInstant(input.To.AddDays(1), new(4, 0), site.TimeZoneId);
    var existing = await tableSessionRepository.Query().AsNoTracking().Where(s => s.VenueId == venue && s.StartsAt < end && s.EndsAt > start).ToArrayAsync(ct);
    var byNight = existing.Where(s => s.PhysicalTableId.HasValue && s.ServiceDate.HasValue)
      .ToDictionary(s => (s.PhysicalTableId!.Value, s.ServiceDate!.Value));
    var byCode = existing.ToLookup(s => s.TableCode, StringComparer.OrdinalIgnoreCase);
    var aliases = existing.Any(s => s.ServiceDate == null) ? await commerceRepository.TableAliasesAsync(venue, tableIds, ct) : [];
    var legacyCodes = aliases.ToLookup(a => a.TableId, a => a.Code);
    var existingIds = existing.Select(s => s.Id).ToArray();
    HashSet<Guid> occupied = existingIds.Length == 0 ? [] : await Occupied(venue, Now)
      .Where(b => b.InventoryId.HasValue && existingIds.Contains(b.InventoryId.Value)).Select(b => b.InventoryId!.Value).ToHashSetAsync(ct);
    var rows = new List<InventoryGenerationRow>();
    for (var date = input.From; date <= input.To; date = date.AddDays(1))
    {
      if (!input.Weekdays!.Contains(date.DayOfWeek))
      {
        continue;
      }
      var hours = EffectiveHours(rules, exceptions.GetValueOrDefault(date), date);
      var (opens, closes) = hours == null ? default : HoursRange(date, hours, site.TimeZoneId);
      var dayStart = NightInstant(date, new(4, 0), site.TimeZoneId);
      var dayEnd = NightInstant(date.AddDays(1), new(4, 0), site.TimeZoneId);
      foreach (var item in input.TableDefaults)
      {
        if (hours == null)
        {
          rows.Add(new(date, item.TableId, "Skipped", "Closed"));
          continue;
        }
        var code = tables[item.TableId].Label.Trim().ToUpperInvariant();
        var session = byNight.GetValueOrDefault((item.TableId, date)) ??
          byCode[code].FirstOrDefault(s => s.StartsAt < dayEnd && s.EndsAt > dayStart) ??
          legacyCodes[item.TableId].SelectMany(alias => byCode[alias]).FirstOrDefault(s => s.ServiceDate == null &&
            s.StartsAt < dayEnd && s.EndsAt > dayStart);
        if (session != null)
        {
          bool same = session.ServiceDate == date && session.PhysicalTableId == item.TableId && session.PlanRevisionId == revision.Id;
          rows.Add(new(date, item.TableId, same ? "Skipped" : "Conflict", occupied.Contains(session.Id) ? "Reserved" : same ? "AlreadyGenerated" : "ExistingSession"));
          continue;
        }
        if (retired.Contains(item.TableId))
        {
          rows.Add(new(date, item.TableId, "Conflict", "Retired"));
          continue;
        }
        if (!ArrivalsWithin(item, date, site.TimeZoneId, opens, closes))
        {
          rows.Add(new(date, item.TableId, "Conflict", "InvalidArrivalOrSaleWindow"));
          continue;
        }
        if (!input.Preview)
        {
          tableSessionRepository.Add(new TableSession
          {
            VenueId = venue,
            ServiceDate = date,
            PhysicalTableId = item.TableId,
            PlanRevisionId = revision.Id,
            TableCode = code,
            Zone = item.Zone.Trim(),
            Price = item.BasisAmount,
            Deposit = item.Deposit,
            Basis = item.Basis.ToString(),
            Capacity = item.Capacity,
            OnSale = true,
            StartsAt = opens,
            EndsAt = closes,
            SaleFrom = item.SaleFrom?.ToUniversalTime(),
            SaleUntil = item.SaleUntil?.ToUniversalTime(),
            AllowedArrivals = item.AllowedArrivals?.Order().ToArray(),
            Version = 1
          });
        }
        rows.Add(new(date, item.TableId, "Created", null));
      }
    }
    var result = new InventoryGenerationResult(rows.Count(r => r.Outcome == "Created"), rows.Count(r => r.Outcome == "Skipped"),
      rows.Count(r => r.Outcome == "Conflict"), rows.ToArray());
    if (!input.Preview)
    {
      receipts.Add(new() { VenueId = venue, ActorId = current.UserId, RequestKey = input.RequestKey, Fingerprint = fingerprint, ResultJson = Json(result) });
      Audit(venue, "inventory.generated", input.PlanRevisionId, null, new { input.From, input.To, result.Created, result.Skipped, result.Conflicts });
    }
    return result;
  }
}
