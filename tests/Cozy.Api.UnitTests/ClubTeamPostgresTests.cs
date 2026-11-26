namespace Cozy.Api.UnitTests;

using Cozy.Application.Abstractions;
using System.Text.Json;
using Cozy.Contracts.Club;
using Cozy.Domain.Features.Gigs;
using Cozy.Infrastructure.Features.VenueMemberships;
using Cozy.Infrastructure.Persistence;
using Cozy.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

public sealed class ClubTeamPostgresTests
{
  private sealed record Caller(Guid UserId) : ICurrentUser
  {
    public string Role => "Store";
    public bool IsAuthenticated => true;
  }

  [Fact]
  public async Task Migrating_a_legacy_branch_preserves_ticket_links_and_scopes_role_changes_to_its_members()
  {
    var ct = TestContext.Current.CancellationToken;
    var connection = Environment.GetEnvironmentVariable("COZY_TEST_POSTGRES");
    Assert.SkipWhen(string.IsNullOrWhiteSpace(connection), "Set COZY_TEST_POSTGRES for this disposable migration and permission test.");
    var cs = new NpgsqlConnectionStringBuilder(connection) { Database = $"cozy_team_test_{Guid.NewGuid():N}" }.ConnectionString;
    var options = new DbContextOptionsBuilder<CozyDbContext>().UseNpgsql(cs).Options;
    await using var db = new CozyDbContext(options);
    try
    {
      await db.Database.MigrateAsync("20261117163819_AddGenresAndRadarFields", ct);
      var branch = Guid.NewGuid();
      var otherBranch = Guid.NewGuid();
      var owner = Guid.NewGuid();
      var secondOwner = Guid.NewGuid();
      var artist = Guid.NewGuid();
      var gig = Guid.NewGuid();
      var cancelled = Guid.NewGuid();
      var ticket = Guid.NewGuid();
      await db.Database.ExecuteSqlInterpolatedAsync($"""
        INSERT INTO venues (id,name,address_line,latitude,longitude,owner_user_id,is_active,genre_ids,created_at)
          VALUES ({branch},'Legacy','Road',13,100,{owner},true,ARRAY[]::uuid[],now()),
                 ({otherBranch},'Second','Road',13,100,{secondOwner},true,ARRAY[]::uuid[],now());
        INSERT INTO artists (id,name,is_band,genre_ids,created_at) VALUES ({artist},'Original',true,ARRAY[]::uuid[],now());
        INSERT INTO gigs (id,venue_id,date,starts_at,ends_at,title,artist_ids,is_cancelled,created_at)
          VALUES ({gig},{branch},DATE '2026-11-23',TIME '23:00',TIME '01:00','Late',ARRAY[{artist}],false,now()),
                 ({cancelled},{branch},DATE '2026-11-23',TIME '23:00',TIME '01:00','Cancelled',ARRAY[{artist}],true,now());
        INSERT INTO ticket_types (id,gig_id,name,price,capacity,sold) VALUES ({ticket},{gig},'Standing',500,15,2);
        """, ct);
      await db.Database.MigrateAsync(ct);
      Assert.Equal(8, await db.Set<ClubRoleRecord>().CountAsync(ct));
      var legacy = await db.Gigs.AsNoTracking().SingleAsync(g => g.Id == new GigId(gig), ct);
      Assert.Equal((branch, GigStatus.Published, 1), (legacy.StageId, legacy.Status, legacy.Version));
      Assert.Equal(new DateTimeOffset(2026, 11, 23, 18, 0, 0, TimeSpan.Zero), legacy.EndsAtUtc);
      Assert.Equal(GigStatus.Cancelled, (await db.Gigs.AsNoTracking().SingleAsync(g => g.Id == new GigId(cancelled), ct)).Status);
      Assert.True((await db.Artists.AsNoTracking().SingleAsync(ct)).IsReviewed);
      Assert.Equal(gig, (await db.TicketTypes.AsNoTracking().SingleAsync(ct)).GigId);

      var team = new ClubTeamService(db, new ClubRoleRepository(db), new Caller(owner));
      var local = (await team.ReadAsync(branch, ct)).Value!;
      var workerRole = local.Roles.Single(r => r.Name == "Scheduler");
      var ownerRole = local.Roles.Single(r => r.Name == "Owner");
      var foreignRole = await db.Set<ClubRoleRecord>().SingleAsync(r => r.VenueId == otherBranch && r.Name == "Scheduler", ct);
      Guid worker = Guid.NewGuid(), colleague = Guid.NewGuid();
      Assert.Equal(403, (await team.ReadAsync(otherBranch, ct)).Error!.Status);
      Assert.Equal(404, (await team.CreateRoleAsync(branch, new("Copied foreign", foreignRole.Id), ct)).Error!.Status);
      Assert.Equal(404, (await team.SetMemberAsync(branch, worker, new(foreignRole.Id, true, 0), ct)).Error!.Status);
      Assert.Equal(403, (await team.SetMemberAsync(branch, owner, new(workerRole.Id, false, 1), ct)).Error!.Status);
      Assert.Equal(403, (await team.UpdateRoleAsync(branch, ownerRole.Id, new(ownerRole.Version,
        new() { [ClubPermission.StaffManage] = false }), ct)).Error!.Status);
      Assert.True((await team.SetMemberAsync(branch, worker, new(workerRole.Id, true, 0), ct)).IsSuccess);
      Assert.True((await team.SetMemberAsync(branch, colleague, new(workerRole.Id, true, 0), ct)).IsSuccess);
      var custom = (await team.CreateRoleAsync(branch, new("Publishing staff", workerRole.Id), ct)).Value!;
      Assert.True((await team.SetMemberAsync(branch, worker, new(custom.Id, true, 1), ct)).IsSuccess);
      Assert.False(await team.HasPermissionAsync(worker, branch, ClubPermission.SchedulePublish, ct));
      var otherTeam = new ClubTeamService(db, new ClubRoleRepository(db), new Caller(secondOwner));
      Assert.True((await otherTeam.SetMemberAsync(otherBranch, worker, new(foreignRole.Id, true, 0), ct)).IsSuccess);
      var grant = new EditClubRole(custom.Version, new() { [ClubPermission.SchedulePublish] = true });
      async Task<int> Grant()
      {
        await using var independent = new CozyDbContext(options);
        var service = new ClubTeamService(independent, new ClubRoleRepository(independent), new Caller(owner));
        var result = await service.UpdateRoleAsync(branch, custom.Id, grant, ct);
        return result.IsSuccess ? 200 : result.Error!.Status;
      }
      var concurrent = await Task.WhenAll(Grant(), Grant());
      Assert.Equal(new[] { 200, 409 }, concurrent.Order().ToArray());
      Assert.True(await team.HasPermissionAsync(worker, branch, ClubPermission.SchedulePublish, ct));
      Assert.False(await team.HasPermissionAsync(colleague, branch, ClubPermission.SchedulePublish, ct));
      Assert.False(await team.HasPermissionAsync(worker, otherBranch, ClubPermission.SchedulePublish, ct));
      Assert.True((await team.SetMemberAsync(branch, worker, new(custom.Id, false, 2), ct)).IsSuccess);
      Assert.False(await team.HasPermissionAsync(worker, branch, ClubPermission.SchedulePublish, ct));
      Assert.Equal(1, await db.Set<ClubAuditEntry>().CountAsync(a => a.EntityId == custom.Id && a.Action == "role.permissions", ct));
      var change = (await team.AuditAsync(branch, ct)).Value!.Single(a => a.EntityId == custom.Id && a.Action == "role.permissions");
      Assert.Equal(owner, change.ActorId);
      Assert.Contains(workerRole.Permission, change.Before);
      Assert.Contains(ClubRolePermissions.ApplyChanges(workerRole.Permission, grant.Changes), change.After);
      var membershipEvents = (await team.AuditAsync(branch, ct)).Value!
        .Where(a => a.Action == "member.assigned" && a.EntityId == worker).OrderBy(a => a.At).ToArray();
      Assert.Equal(3, membershipEvents.Length);
      Assert.Null(membershipEvents[0].Before);
      Assert.Equal(workerRole.Permission, AuditMask(membershipEvents[0].After!));
      Assert.Equal(workerRole.Permission, AuditMask(membershipEvents[1].Before!));
      Assert.Equal(custom.Permission, AuditMask(membershipEvents[1].After!));
      Assert.Equal(ClubRolePermissions.ApplyChanges(custom.Permission, grant.Changes), AuditMask(membershipEvents[2].Before!));
      Assert.Equal(new string('0', custom.Permission.Length), AuditMask(membershipEvents[2].After!));

      var catalogStaff = Guid.NewGuid();
      var catalogRole = (await team.CreateRoleAsync(branch, new("Weekend artist desk", null), ct)).Value!;
      var readers = ClubPermissionGroups.ArtistCatalogReader;
      Assert.True((await team.SetMemberAsync(branch, catalogStaff, new(catalogRole.Id, true, 0), ct)).IsSuccess);
      Assert.False(await team.HasAnyPermissionAsync(catalogStaff, branch, readers, ct));

      catalogRole = (await team.UpdateRoleAsync(branch, catalogRole.Id, new(catalogRole.Version,
        new() { [ClubPermission.ArtistsManage] = true }), ct)).Value!;
      Assert.True(await team.HasAnyPermissionAsync(catalogStaff, branch, readers, ct));
      Assert.False(await team.HasAnyPermissionAsync(catalogStaff, otherBranch, readers, ct));
      Assert.False(await team.HasAnyPermissionAsync(catalogStaff, branch, ClubPermissionGroups.DealReader, ct));
      Assert.False(await team.HasAnyPermissionAsync(catalogStaff, branch, [], ct));

      Assert.True((await team.UpdateRoleAsync(branch, catalogRole.Id, new(catalogRole.Version,
        new() { [ClubPermission.ArtistsManage] = false, [ClubPermission.ScheduleView] = true }), ct)).IsSuccess);
      Assert.True(await team.HasAnyPermissionAsync(catalogStaff, branch, readers, ct));
      Assert.True((await team.SetMemberAsync(branch, catalogStaff, new(catalogRole.Id, false, 1), ct)).IsSuccess);
      Assert.False(await team.HasAnyPermissionAsync(catalogStaff, branch, readers, ct));

      await using var separate = new CozyDbContext(options);
      var fk = await Assert.ThrowsAsync<PostgresException>(async () => await separate.Database.ExecuteSqlInterpolatedAsync($"""
        INSERT INTO venue_memberships (venue_id,user_id,role_id,is_active,version)
          VALUES ({branch},{Guid.NewGuid()},{foreignRole.Id},true,1)
        """, ct));
      Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, fk.SqlState);
      var constraint = await Assert.ThrowsAsync<PostgresException>(async () => await separate.Database.ExecuteSqlInterpolatedAsync(
        $"UPDATE club_roles SET permission = '012' WHERE id = {workerRole.Id}", ct));
      Assert.Equal(PostgresErrorCodes.CheckViolation, constraint.SqlState);
    }
    finally { await db.Database.EnsureDeletedAsync(CancellationToken.None); }
  }

  private static string AuditMask(string snapshot)
  {
    using var json = JsonDocument.Parse(snapshot);
    return json.RootElement.GetProperty("EffectivePermission").GetString()!;
  }
}
