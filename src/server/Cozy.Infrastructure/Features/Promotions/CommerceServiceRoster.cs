namespace Cozy.Infrastructure.Features.Promotions;

using System.Globalization;
using System.Text.Json;
using Cozy.Contracts.Club;
using Cozy.Contracts.Features.Bookings;
using Cozy.Contracts.Features.Promotions;
using Cozy.Domain.Features.Promotions;

public sealed partial class CommerceService
{
  private static readonly JsonSerializerOptions BookingReadJson = new(JsonSerializerDefaults.Web);

  public async Task<BookingRosterPage> Roster(Guid venue, DateOnly serviceDate, BookingState? status, string? search,
    int limit, string? cursor, CancellationToken ct)
  {
    await Require(venue, ct, ClubPermission.BookingsView);
    Check(serviceDate != default && limit is >= 1 and <= 100 && (search?.Length ?? 0) <= 100,
      "serviceDate", "Specify a service date, a valid page size and a short search term.");
    var now = Now;
    var query = promotionReservationRepository.Query().AsNoTracking().Where(x => x.VenueId == venue && x.ServiceDate == serviceDate);
    if (status is { } selected)
    {
      var state = (ReservationStatus)selected;
      query = selected switch
      {
        BookingState.Expired => query.Where(x => x.Status == ReservationStatus.Expired || x.Status == ReservationStatus.Held && x.ExpiresAt <= now),
        BookingState.Held => query.Where(x => x.Status == ReservationStatus.Held && x.ExpiresAt > now),
        _ => query.Where(x => x.Status == state)
      };
    }
    if (!string.IsNullOrWhiteSpace(search))
    {
      string term = search.Trim().ToLowerInvariant();
      query = query.Where(x => (x.BookingName != null && x.BookingName.ToLower().Contains(term)) ||
        (x.Reference != null && x.Reference.ToLower().Contains(term)) ||
        (x.TableCode != null && x.TableCode.ToLower().Contains(term)));
    }
    if (cursor is not null)
    {
      var parts = cursor.Split('_');
      if (parts.Length != 2 || !DateTimeOffset.TryParseExact(parts[0], "O", CultureInfo.InvariantCulture,
        DateTimeStyles.None, out var time) || !Guid.TryParseExact(parts[1], "N", out var id))
      {
        throw new Cozy.Application.Features.Promotions.CommerceException("Invalid booking cursor.", 422, "cursor");
      }
      time = time.ToUniversalTime();
      query = query.Where(x => (x.ArrivalAt ?? x.FirstPerformanceAt ?? x.UseFrom) > time ||
        ((x.ArrivalAt ?? x.FirstPerformanceAt ?? x.UseFrom) == time && x.Id.CompareTo(id) > 0));
    }
    var rows = await query.OrderBy(x => x.ArrivalAt ?? x.FirstPerformanceAt ?? x.UseFrom).ThenBy(x => x.Id)
      .Take(limit + 1).ToArrayAsync(ct);
    var page = rows.Take(limit).ToArray();
    var ids = page.Select(x => x.Id).ToArray();
    var arrivals = await redemptionRepository.Query().AsNoTracking().Where(x => ids.Contains(x.Id))
      .ToDictionaryAsync(x => x.Id, x => (DateTimeOffset?)x.UsedAt, ct);
    var items = page.Select(x => RosterItem(x, arrivals.GetValueOrDefault(x.Id), now)).ToArray();
    return new(items, rows.Length > limit ? $"{items[^1].ScheduledAt:O}_{items[^1].Id:N}" : null);
  }

  private static BookingMoney? ReadMoney(PromotionReservation row)
  {
    return row.MoneyJson is null ? null : JsonSerializer.Deserialize<BookingMoney>(row.MoneyJson, BookingReadJson);
  }

  private static BookingRosterRow RosterItem(PromotionReservation row, DateTimeOffset? arrival, DateTimeOffset now)
  {
    var state = row.Status == ReservationStatus.Held && row.ExpiresAt <= now ? BookingState.Expired : (BookingState)row.Status;
    return new(row.Id, row.Reference ?? row.Id.ToString("N"), row.ServiceDate!.Value, row.BookingName, row.TableCode,
      row.PartySize, row.ArrivalAt ?? row.FirstPerformanceAt ?? row.UseFrom, state,
      row.PaidAmount, ReadMoney(row)?.VenueBalance ?? 0, arrival);
  }

  public async Task<StaffBookingDetails> StaffBooking(Guid venue, Guid id, CancellationToken ct)
  {
    await Require(venue, ct, ClubPermission.BookingsView);
    var row = Found(await promotionReservationRepository.Query().AsNoTracking().SingleOrDefaultAsync(
      x => x.Id == id && x.VenueId == venue && x.ServiceDate != null, ct));
    var arrived = await redemptionRepository.FindByKeyAsync([id], ct);
    var lines = await unitOfWork.Repository<BookingLine>().Query().AsNoTracking().Where(x => x.ReservationId == id)
      .OrderBy(x => x.Id).Select(x => new StaffBookingLine(x.Name, x.Quantity, x.UnitPrice)).ToArrayAsync(ct);
    return new(RosterItem(row, arrived?.UsedAt, Now), row.Name, row.Terms, ReadMoney(row), lines);
  }

  private async Task<BookingArrivalResult?> AdmissionReplay(Guid venue, Guid target, DateOnly date, Guid key, string operation, CancellationToken ct)
  {
    var saved = await unitOfWork.Repository<AdmissionReceipt>().FindByKeyAsync([current.UserId, operation, key], ct);
    if (saved == null)
    {
      return null;
    }
    Check(saved.VenueId == venue && saved.TargetId == target && saved.ServiceDate == date,
      "requestKey", "This admission request key was already used for another admission.", 409);
    return new(saved.ArrivedAt, true);
  }

  private BookingArrivalResult SaveAdmission(Guid venue, Guid target, DateOnly date, Guid key, string operation, DateTimeOffset at, bool recorded)
  {
    unitOfWork.Repository<AdmissionReceipt>().Add(new()
    {
      ActorId = current.UserId,
      Operation = operation,
      RequestKey = key,
      VenueId = venue,
      TargetId = target,
      ServiceDate = date,
      ArrivedAt = at
    });
    return new(at, recorded);
  }

  public Task<BookingArrivalResult> RecordArrival(Guid venue, Guid id, RecordBookingArrival input, CancellationToken ct)
  {
    return Write(venue, async () =>
    {
      await Require(venue, ct, ClubPermission.BookingsCheckIn);
      Check(input.RequestKey != Guid.Empty && input.ServiceDate != default, "requestKey", "Provide the service night and request key.");
      var row = Found(await promotionReservationRepository.Query().SingleOrDefaultAsync(x => x.Id == id && x.VenueId == venue, ct));
      Check(row.InventoryId.HasValue && row.Status == ReservationStatus.Confirmed && row.ServiceDate == input.ServiceDate,
        "serviceDate", "A confirmed table booking for this night is required.", 409);
      var replay = await AdmissionReplay(venue, id, input.ServiceDate, input.RequestKey, "group", ct);
      if (replay != null)
      {
        return replay;
      }
      var previous = await redemptionRepository.FindByKeyAsync([id], ct);
      if (previous != null)
      {
        return SaveAdmission(venue, id, input.ServiceDate, input.RequestKey, "group", previous.UsedAt, true);
      }
      var benefit = Found(await bookingBenefitRepository.FindByKeyAsync([id], ct));
      var now = Now;
      Check(benefit.UseFrom <= now && now < benefit.UseUntil, "arrival", "This admission is outside its use window.", 409);
      redemptionRepository.Add(new Redemption { Id = id, StaffId = current.UserId, UsedAt = now });
      Audit(venue, "booking.arrived", id, null, new { input.RequestKey, at = now });
      return SaveAdmission(venue, id, input.ServiceDate, input.RequestKey, "group", now, false);
    }, ct);
  }

  public Task<BookingArrivalResult> ScanTicket(Guid venue, ScanNightTicket input, CancellationToken ct)
  {
    return Write(venue, async () =>
    {
      await Require(venue, ct, ClubPermission.BenefitsRedeem);
      Check(input.RequestKey != Guid.Empty && input.ServiceDate != default && !string.IsNullOrWhiteSpace(input.Code)
        && input.Code.Length <= 80, "code", "Enter an admission code and service date.");
      var code = input.Code.Trim().ToUpperInvariant();
      var ticket = Found(await ticketRepository.Query().SingleOrDefaultAsync(x => x.Code == code, ct));
      var tier = Found(await ticketTypeRepository.FindByKeyAsync([new TicketTypeId(ticket.TicketTypeId)], ct));
      var gig = Found(await gigRepository.Query().SingleOrDefaultAsync(x => x.Id == new GigId(tier.GigId) && x.VenueId == venue, ct));
      Check(gig.Date == input.ServiceDate && gig.Status == GigStatus.Published, "serviceDate", "Invalid performance night.", 409);
      var booking = await (from line in bookingLineRepository.Query()
                           join reservation in promotionReservationRepository.Query() on line.ReservationId equals reservation.Id
                           where line.OrderId == ticket.TicketOrderId
                           select reservation).SingleOrDefaultAsync(ct);
      Check(booking == null || booking.Status == ReservationStatus.Confirmed && booking.VenueId == venue && booking.ServiceDate == input.ServiceDate,
        "serviceDate", "This admission belongs to another booking night.", 409);
      var replay = await AdmissionReplay(venue, ticket.Id.Value, input.ServiceDate, input.RequestKey, "ticket", ct);
      if (replay != null)
      {
        return replay;
      }
      if (ticket.Status == TicketStatus.CheckedIn && ticket.CheckedInAt is { } original)
      {
        return SaveAdmission(venue, ticket.Id.Value, input.ServiceDate, input.RequestKey, "ticket", original, true);
      }
      var now = Now;
      Check(gig.StartsAtUtc <= now && now < gig.EndsAtUtc && (booking == null || booking.UseFrom <= now && now < booking.UseUntil),
        "code", "This ticket is outside its use window.", 409);
      Check(ticket.Status == TicketStatus.Issued, "code", "The ticket is unavailable for admission.", 409);
      ticket.CheckIn(now);
      Audit(venue, "ticket.admitted", ticket.Id.Value, null, new { input.RequestKey, at = now });
      return SaveAdmission(venue, ticket.Id.Value, input.ServiceDate, input.RequestKey, "ticket", now, false);
    }, ct);
  }
}
