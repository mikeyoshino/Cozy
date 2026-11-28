namespace Cozy.Infrastructure.Features.Promotions;

using System.Text.Json;
using Cozy.Application.Features.Promotions;
using Cozy.Contracts.Club;
using Cozy.Contracts.Features.Bookings;
using Cozy.Contracts.Features.Promotions;
using Cozy.Domain.Common;
using Cozy.Domain.Features.Promotions;
using Cozy.Infrastructure.Features.VenueMemberships;
using Cozy.Infrastructure.Features.Gigs;
using Cozy.Infrastructure.Features.Artists;
using Npgsql;

public sealed partial class CommerceService(IUnitOfWork unitOfWork, ICommerceRepository commerceRepository,
  ITransactionLocks locks, IClubAccess access, ICurrentUser current,
  TimeProvider clock, ArtistImageStore images, IBookingPaymentProvider? paymentProvider = null) : IPublicOffers
{
  private readonly IRepository<ApprovedCampaign> approvedCampaignRepository = unitOfWork.Repository<ApprovedCampaign>();
  private readonly IRepository<BookingBenefit> bookingBenefitRepository = unitOfWork.Repository<BookingBenefit>();
  private readonly IRepository<BookingInboxMessage> bookingInboxMessageRepository = unitOfWork.Repository<BookingInboxMessage>();
  private readonly IRepository<BookingInboxPreference> bookingInboxPreferenceRepository = unitOfWork.Repository<BookingInboxPreference>();
  private readonly IRepository<ClubAuditEntry> clubAuditEntryRepository = unitOfWork.Repository<ClubAuditEntry>();
  private readonly IRepository<CommerceReceipt> commerceReceiptRepository = unitOfWork.Repository<CommerceReceipt>();
  private readonly IRepository<DealEngagement> dealEngagementRepository = unitOfWork.Repository<DealEngagement>();
  private readonly IRepository<Gig> gigRepository = unitOfWork.Repository<Gig>();
  private readonly IRepository<LiveOffer> liveOfferRepository = unitOfWork.Repository<LiveOffer>();
  private readonly IRepository<PerformanceFollowUp> performanceFollowUpRepository = unitOfWork.Repository<PerformanceFollowUp>();
  private readonly IRepository<PromotionReservation> promotionReservationRepository = unitOfWork.Repository<PromotionReservation>();
  private readonly IRepository<PromotionTemplate> promotionTemplateRepository = unitOfWork.Repository<PromotionTemplate>();
  private readonly IRepository<ProviderReceipt> providerReceiptRepository = unitOfWork.Repository<ProviderReceipt>();
  private readonly IRepository<Redemption> redemptionRepository = unitOfWork.Repository<Redemption>();
  private readonly IRepository<TableSession> tableSessionRepository = unitOfWork.Repository<TableSession>();
  private readonly IRepository<Ticket> ticketRepository = unitOfWork.Repository<Ticket>();
  private readonly IRepository<TicketOrder> ticketOrderRepository = unitOfWork.Repository<TicketOrder>();
  private readonly IRepository<TicketType> ticketTypeRepository = unitOfWork.Repository<TicketType>();
  private readonly IRepository<Venue> venueRepository = unitOfWork.Repository<Venue>();

  private IBookingPaymentProvider Payments => paymentProvider ?? new UnconfiguredBookingPaymentProvider();
  private DateTimeOffset Now
  {
    get
    {
      // PostgreSQL timestamps retain microseconds. Return the same instant on the first
      // response and on a subsequent read, including repeat front-desk scans.
      var value = clock.GetUtcNow();
      return TimestampPrecision.TruncateToMicroseconds(value);
    }
  }

  private Task Require(Guid venue, CancellationToken ct, ClubPermission permission)
  {
    return RequireAny(venue, ct, [permission]);
  }

  private async Task RequireAny(Guid venue, CancellationToken ct, IReadOnlyList<ClubPermission> permissions)
  {
    if (!await access.HasAnyPermissionAsync(current.UserId, venue, permissions, ct))
    {
      throw new CommerceException("You do not have permission to perform this operation at the selected venue.", 403);
    }
  }

  private void RequireCustomer()
  {
    if (current.UserId == Guid.Empty)
    {
      throw new CommerceException("Sign in to book.", 401);
    }
  }

  private static void Check(bool condition, string field, string reason, int status = 422)
  {
    if (!condition)
    {
      throw new CommerceException(reason, status, field);
    }
  }

  private static void MatchVersion(int version, int expected)
    => Check(version == expected, "version", "The record has changed. Reload it before saving.", 409);

  private static T Found<T>(T? item) where T : class => item ?? throw new CommerceException("The requested item was not found.", 404);
  private static string Json<T>(T value) => JsonSerializer.Serialize(value);
  private static PromotionInput Terms(string json) => JsonSerializer.Deserialize<PromotionInput>(json)!;
  private void Audit(Guid venue, string action, Guid entity, object? before, object after)
    => clubAuditEntryRepository.Add(ClubAuditEntry.Record(venue, current.UserId, action, entity, before, after));

  // Schedule, inventory and booking writers share this venue lock. A cancellation sees
  // previously committed bookings and a later payment observes the cancelled performance.
  // A separate seat of the same name in another venue never competes for this allocation.
  private async Task<T> Write<T>(Guid venue, Func<Task<T>> operation, CancellationToken ct)
  {
    try
    {
      return await unitOfWork.ExecuteInTransactionAsync(async () =>
      {
        await locks.LockVenueAsync(venue, ct);
        await ExpireLocked(venue, ct);
        var result = await operation();
        await unitOfWork.SaveChangesAsync(ct);
        return result;
      }, ct);
    }
    catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
    {
      throw new CommerceException("The request key or inventory item has already been used. Check the booking.");
    }
  }

  private IQueryable<PromotionReservation> Occupied(Guid venue, DateTimeOffset now) =>
    promotionReservationRepository.Query().Where(x => x.VenueId == venue &&
      (x.Status == ReservationStatus.Confirmed || x.Status == ReservationStatus.Held && x.ExpiresAt > now));

  private static InventoryInput Details(TableSession x) => new(x.TableCode, x.Zone, x.Capacity, x.Price,
    x.StartsAt, x.EndsAt, x.OnSale, x.GigId, x.Version, x.ServiceDate, x.PhysicalTableId, x.PlanRevisionId,
    x.Basis == null ? null : Enum.Parse<BookingPriceBasis>(x.Basis), x.Deposit, x.AllowedArrivals, x.SaleFrom, x.SaleUntil);

  public async Task<InventoryItem[]> Inventory(Guid venue, CancellationToken ct, bool currentOnly = false, DateOnly? from = null, DateOnly? to = null)
  {
    await Require(venue, ct, ClubPermission.InventoryManage);
    var now = Now;
    var query = tableSessionRepository.Query().AsNoTracking().Where(x => x.VenueId == venue);
    if (from.HasValue || to.HasValue)
    {
      Check(from.HasValue && to.HasValue && from <= to && to < DateOnly.MaxValue && to.Value.DayNumber - from.Value.DayNumber <= 365,
        "from", "Provide an inclusive inventory range of at most 366 days.");
      var zone = await venueRepository.Query().Where(v => v.Id == new VenueId(venue)).Select(v => v.TimeZoneId).SingleAsync(ct);
      var start = NightInstant(from!.Value, new(4, 0), zone);
      var end = NightInstant(to!.Value.AddDays(1), new(4, 0), zone);
      query = query.Where(x => x.ServiceDate >= from && x.ServiceDate <= to || x.ServiceDate == null && x.StartsAt < end && x.EndsAt > start);
    }
    if (currentOnly)
    {
      query = query.Where(x => x.StartsAt <= now && x.EndsAt > now);
    }

    var occupied = await Occupied(venue, now).Where(x => query.Any(t => t.Id == x.InventoryId))
      .Select(x => x.InventoryId).ToHashSetAsync(ct);
    var tables = await query.OrderBy(x => x.StartsAt).ThenBy(x => x.TableCode).ToListAsync(ct);
    var gigs = await SellableGigs(venue, now, ct);
    return tables.Select(t => new InventoryItem(t.Id, Details(t),
      t.OnSale && t.EndsAt > now && (t.GigId == null || gigs.Contains(t.GigId.Value)) && !occupied.Contains(t.Id),
      occupied.Contains(t.Id))).ToArray();
  }

  private async Task<HashSet<Guid>> SellableGigs(Guid venue, DateTimeOffset now, CancellationToken ct)
  {
    var ids = await gigRepository.Query().AsNoTracking().Where(x => x.VenueId == venue && x.Status == GigStatus.Published && x.EndsAtUtc > now)
      .Select(x => x.Id).ToArrayAsync(ct);
    return ids.Select(x => x.Value).ToHashSet();
  }

  public Task<InventoryItem> SaveInventory(Guid venue, Guid? id, InventoryInput input, CancellationToken ct)
    => Write(venue, async () =>
    {
      await Require(venue, ct, ClubPermission.InventoryManage);
      Check(!string.IsNullOrWhiteSpace(input.TableCode) && input.TableCode.Length <= 80, "tableCode", "Enter a table code.");
      Check(!string.IsNullOrWhiteSpace(input.Zone) && input.Zone.Length <= 100, "zone", "Enter a table zone.");
      Check(input.Capacity > 0, "capacity", "Seating capacity must be greater than zero.");
      Check(input.Price is >= 0 and <= 99999999m && decimal.Round(input.Price, 2) == input.Price, "price", "Enter a nonnegative table price with up to two decimal places.");
      Check(input.StartsAt < input.EndsAt, "endsAt", "The session must end after it starts.");
      if (input.GigId is Guid gig)
      {
        Check(await gigRepository.Query().AnyAsync(g => g.Id == new GigId(gig) && g.VenueId == venue, ct), "gigId", "Select a performance at this venue.");
      }

      var code = input.TableCode.Trim().ToUpperInvariant();
      var starts = input.StartsAt.ToUniversalTime();
      var ends = input.EndsAt.ToUniversalTime();
      var overlap = await tableSessionRepository.Query().AnyAsync(x => x.VenueId == venue && x.Id != id && x.TableCode == code
        && x.StartsAt < ends && starts < x.EndsAt, ct);
      Check(!overlap, "startsAt", "The table already has a session that overlaps the selected time.", 409);
      var row = id is null ? new TableSession { VenueId = venue } :
        Found(await tableSessionRepository.Query().SingleOrDefaultAsync(x => x.VenueId == venue && x.Id == id, ct));
      MatchVersion(row.Version, input.Version);
      await ValidateNightInventory(venue, id, input, row, ct);
      var before = id is null ? null : Details(row);
      if (id.HasValue && row.ServiceDate == null)
      {
        Check(row.TableCode == code, "tableCode", "The table code cannot be changed after the session is created.", 409);
      }

      bool busy = id.HasValue && await Occupied(venue, Now).AnyAsync(x => x.InventoryId == id, ct);
      if (busy)
      {
        Check(row.TableCode == code && row.StartsAt == input.StartsAt && row.EndsAt == input.EndsAt && row.GigId == input.GigId && row.PlanRevisionId == input.PlanRevisionId,
          "tableCode", "This session has bookings. Its table, performance, and times cannot be changed.", 409);
      }

      if (id is null)
      {
        tableSessionRepository.Add(row);
      }

      row.TableCode = code;
      row.Zone = input.Zone.Trim();
      row.Capacity = input.Capacity;
      row.Price = input.Price;
      row.StartsAt = starts;
      row.EndsAt = ends;
      row.OnSale = input.OnSale;
      row.GigId = input.GigId;
      ApplyNightFields(row, input);
      row.Version++;
      Audit(venue, "inventory.saved", row.Id, before, Details(row));
      return new InventoryItem(row.Id, Details(row), !busy && row.OnSale && row.EndsAt > Now &&
        (row.GigId == null || (await SellableGigs(venue, Now, ct)).Contains(row.GigId.Value)), busy);
    }, ct);

  public async Task<TicketOption[]> Tickets(Guid venue, CancellationToken ct)
  {
    await RequireAny(venue, ct, ClubPermissionGroups.TicketCatalogReader);
    var gigIds = (await SellableGigs(venue, Now, ct)).ToArray();
    var tickets = await ticketTypeRepository.Query().AsNoTracking().Where(x => gigIds.Contains(x.GigId)).ToListAsync(ct);
    return tickets.Select(t => new TicketOption(t.Id.Value, t.GigId, t.Name, t.Price, t.Remaining)).ToArray();
  }

  public async Task<SponsorOption[]> Sponsors(Guid venue, CancellationToken ct)
  {
    await RequireAny(venue, ct, ClubPermissionGroups.PromotionReader);
    var rows = await approvedCampaignRepository.Query().AsNoTracking().Where(x => x.VenueId == venue && x.ApprovedUntil > Now).ToListAsync(ct);
    return [new("Venue", "Venue"), .. rows.Select(x => new SponsorOption(x.Id.ToString(), x.Name))];
  }

  private async Task ValidateSponsor(Guid venue, PromotionInput p, DateTimeOffset end, CancellationToken ct)
  {
    if (p.Sponsor == "Venue")
    {
      return;
    }

    end = end.ToUniversalTime();
    Check(Guid.TryParse(p.Sponsor, out var campaign) && await approvedCampaignRepository.Query().AnyAsync(x =>
      x.VenueId == venue && x.Id == campaign && x.ApprovedUntil >= end, ct), "sponsor", "Select a campaign approved for this venue and period.");
  }

  public async Task<PromotionItem[]> Promotions(Guid venue, CancellationToken ct)
  {
    await RequireAny(venue, ct, ClubPermissionGroups.PromotionReader);
    var rows = await promotionTemplateRepository.Query().AsNoTracking().Where(x => x.VenueId == venue).ToListAsync(ct);
    return rows.Select(x => new PromotionItem(x.Id, Terms(x.TermsJson))).OrderBy(x => x.Details.Name).ToArray();
  }

  public Task<PromotionItem> SavePromotion(Guid venue, Guid? id, PromotionInput input, CancellationToken ct)
    => Write(venue, async () =>
    {
      await Require(venue, ct, ClubPermission.PromotionsManage);
      Check(!string.IsNullOrWhiteSpace(input.Name) && input.Name.Length <= 160, "name", "Enter a promotion name of up to 160 characters.");
      Check(!string.IsNullOrWhiteSpace(input.Description) && input.Description.Length <= 2000, "description", "Enter an offer description.");
      Check(Enum.IsDefined(input.Kind), "kind", "Select a benefit type.");
      Check(input.Kind == OfferKind.Benefit || input.Value > 0 && input.Value <= 99999999m, "value", "The discount must be greater than zero.");
      Check(input.Kind != OfferKind.Percent || input.Value <= 100, "value", "The discount cannot exceed 100 percent.");
      Check(input.ClaimFrom < input.ClaimUntil, "claimUntil", "The claim period must end after it starts.");
      Check(input.UseFrom < input.UseUntil && input.UseUntil > input.ClaimFrom, "useUntil", "The redemption period must allow the benefit to be used after booking.");
      Check(input.PerAccount > 0, "perAccount", "Allow at least one claim per account.");
      Check(input.Quota is null or > 0, "quota", "The quota must be greater than zero.");
      await ValidateBookingDeal(venue, input, ct);
      Check(input.EligibleTableIds is { Length: > 0 } || input.GigId.HasValue || input.TicketTypeId.HasValue || !string.IsNullOrWhiteSpace(input.Zone) ||
        !string.IsNullOrWhiteSpace(input.TableCode), "zone", "Select a participating performance, ticket type, zone, or table.");
      if (input.GigId is Guid gig)
      {
        Check(await gigRepository.Query().AnyAsync(g => g.Id == new GigId(gig) && g.VenueId == venue, ct), "gigId", "Select a performance at this venue.");
      }

      if (input.TicketTypeId is Guid ticketId)
      {
        Check(string.IsNullOrWhiteSpace(input.Zone) && string.IsNullOrWhiteSpace(input.TableCode), "ticketTypeId", "Choose either tickets or tables for this promotion.");
        var ticket = await ticketTypeRepository.FindByKeyAsync([new TicketTypeId(ticketId)], ct);
        Check(ticket != null && (input.GigId == null || input.GigId == ticket.GigId) &&
          await gigRepository.Query().AnyAsync(g => g.VenueId == venue && g.Id == new GigId(ticket.GigId), ct), "ticketTypeId", "The ticket type does not belong to the selected performance or venue.");
      }
      await ValidateSponsor(venue, input, input.ClaimUntil, ct);
      var row = id == null ? new PromotionTemplate { VenueId = venue } :
        Found(await promotionTemplateRepository.Query().SingleOrDefaultAsync(x => x.VenueId == venue && x.Id == id, ct));
      MatchVersion(row.Version, input.Version);
      var before = id == null ? null : Terms(row.TermsJson);
      if (id == null)
      {
        promotionTemplateRepository.Add(row);
      }

      row.Version++;
      var details = input with
      {
        Name = input.Name.Trim(),
        Zone = input.Zone?.Trim(),
        TableCode = input.TableCode?.Trim().ToUpperInvariant(),
        Terms = input.Terms ?? "",
        Version = row.Version
      };
      row.TermsJson = Json(details);
      Audit(venue, "promotion.saved", row.Id, before, details);
      return new PromotionItem(row.Id, details);
    }, ct);
}
