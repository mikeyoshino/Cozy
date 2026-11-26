namespace Cozy.Infrastructure.Features.Venues;

using Cozy.Contracts.Club;
using Cozy.Contracts.Common;
using Cozy.Infrastructure.Features.VenueMemberships;
using Npgsql;

public sealed class FloorPlanService(IUnitOfWork work, IClubAccess access, ICurrentUser caller, ITransactionLocks locks)
{
  private readonly IRepository<VenueFloorPlan> plans = work.Repository<VenueFloorPlan>();

  public async Task<Result<FloorPlanDetails[]>> ListAsync(Guid venueId, CancellationToken ct)
  {
    if (!await access.HasPermissionAsync(caller.UserId, venueId, ClubPermission.InventoryManage, ct))
    {
      return ApiError.From(CommonErrorCode.Forbidden);
    }

    var rows = await plans.Query().AsNoTracking().Where(plan => plan.VenueId == new VenueId(venueId))
      .OrderBy(plan => plan.Name).ThenBy(plan => plan.Id).ToListAsync(ct);
    return rows.Select(plan => plan.Details()).ToArray();
  }

  public Task<Result<FloorPlanDetails>> SaveAsync(Guid venueId, Guid id, FloorPlanDetails input, CancellationToken ct)
    => work.ExecuteInTransactionAsync(async () =>
    {
      await locks.LockVenueAsync(venueId, ct);
      return await SaveLocked(venueId, id, input, ct);
    }, ct, result => result.IsSuccess);

  private async Task<Result<FloorPlanDetails>> SaveLocked(Guid venueId, Guid id, FloorPlanDetails input, CancellationToken ct)
  {
    if (!await access.HasPermissionAsync(caller.UserId, venueId, ClubPermission.InventoryManage, ct))
    {
      return ApiError.From(CommonErrorCode.Forbidden);
    }

    if (input.Id != id || !input.IsValid())
    {
      return ApiError.From(CommonErrorCode.ValidationFailed);
    }

    var venue = new VenueId(venueId);
    var plan = await plans.FindAsync(row => row.VenueId == venue && row.Id == id, ct);
    if ((plan?.Version ?? 0) != input.Version)
    {
      return ApiError.From(CommonErrorCode.Conflict);
    }

    var previous = plan?.Details();
    var normalized = new List<FloorTable>();
    var physicalIds = input.Tables.Where(t => t.TableId.HasValue).Select(t => t.TableId!.Value)
      .Concat(previous?.Tables.Where(t => t.TableId.HasValue).Select(t => t.TableId!.Value) ?? []).Distinct().ToArray();
    var physicalTables = work.Repository<VenuePhysicalTable>();
    var physical = await physicalTables.Query().Where(t => physicalIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, ct);
    foreach (var item in input.Tables)
    {
      var old = previous?.Tables.SingleOrDefault(t => item.ObjectId.HasValue ? t.ObjectId == item.ObjectId : t.Cell == item.Cell);
      if (!item.ObjectId.HasValue && previous != null)
      {
        var byLabel = previous.Tables.SingleOrDefault(t => string.Equals(t.Label.Trim(), item.Label.Trim(), StringComparison.OrdinalIgnoreCase));
        if (old != null && byLabel != null && old.Cell != byLabel.Cell)
        {
          return ApiError.From(CommonErrorCode.Conflict);
        }
        old ??= byLabel;
      }
      if ((item.TableId.HasValue && old?.TableId != null && item.TableId != old.TableId) ||
          (old?.TableId != null && !item.IsTable))
      {
        return ApiError.From(CommonErrorCode.ValidationFailed);
      }
      var objectId = item.ObjectId ?? old?.ObjectId ?? Guid.NewGuid();
      var tableId = item.IsTable ? item.TableId ?? old?.TableId ?? Guid.NewGuid() : (Guid?)null;
      if (tableId is Guid key)
      {
        if (!physical.TryGetValue(key, out var table))
        {
          table = new VenuePhysicalTable { Id = key, VenueId = venueId };
          physical.Add(key, table);
          physicalTables.Add(table);
        }
        if (table.VenueId != venueId)
        {
          return ApiError.From(CommonErrorCode.NotFound);
        }
        if (table.Retired)
        {
          return ApiError.From(CommonErrorCode.ValidationFailed);
        }
        table.Code = item.Label.Trim();
      }
      normalized.Add(item with { ObjectId = objectId, TableId = tableId });
    }
    input = input with { Tables = normalized.ToArray(), PlanRevisionId = Guid.NewGuid() };
    if (!input.IsValid())
    {
      return ApiError.From(CommonErrorCode.ValidationFailed);
    }

    var retained = normalized.Where(t => t.TableId.HasValue).Select(t => t.TableId!.Value).ToHashSet();
    var removed = previous?.Tables.Where(t => t.TableId.HasValue && !retained.Contains(t.TableId.Value))
      .Select(t => t.TableId!.Value).ToArray() ?? [];
    if (removed.Length > 0)
    {
      var others = await plans.Query().AsNoTracking().Where(p => p.VenueId == venue && p.Id != id).ToArrayAsync(ct);
      var shared = others.SelectMany(p => p.Details().Tables).Where(t => t.TableId.HasValue).Select(t => t.TableId!.Value).ToHashSet();
      foreach (var key in removed.Where(key => !shared.Contains(key)))
      {
        physical[key].Retired = true;
      }
    }
    if (plan is null)
    {
      plan = new VenueFloorPlan { Id = id, VenueId = venue };
      plans.Add(plan);
    }

    plan.Apply(input);
    work.Repository<VenueFloorRevision>().Add(new()
    {
      Id = input.PlanRevisionId.Value, VenueId = venueId, PlanId = id, Version = plan.Version, ObjectsJson = plan.TablesJson
    });
    work.Repository<ClubAuditEntry>().Add(ClubAuditEntry.Record(venueId, caller.UserId, "floor.saved", id, previous, plan.Details()));
    try
    {
      await work.SaveChangesAsync(ct);
    }
    catch (DbUpdateConcurrencyException)
    {
      return ApiError.From(CommonErrorCode.Conflict);
    }
    catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
    {
      return ApiError.From(CommonErrorCode.Conflict);
    }

    return plan.Details();
  }
}
