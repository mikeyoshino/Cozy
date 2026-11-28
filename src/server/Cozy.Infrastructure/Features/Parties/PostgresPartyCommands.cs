namespace Cozy.Infrastructure.Features.Parties;

using Cozy.Application.Common.Diagnostics;
using Cozy.Application.Features.Parties;
using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Parties;
using Cozy.Contracts.Features.Parties.CreateParty;
using Cozy.Contracts.Features.Parties.ChangeParty;
using Cozy.Domain.Features.Chat;
using Cozy.Domain.Features.Parties;
using Cozy.Infrastructure.Persistence;
using System.Security.Cryptography;
using System.Text.Json;

public sealed class PostgresPartyCommands(CozyDbContext db, ISocialTransactionLocks locks, TimeProvider clock) : IPartyCommands
{
  public Task<Result<PartyDto>> CreateAsync(UserId actor, CreatePartyCommand command, CancellationToken ct)
  {
    var partyId = Guid.NewGuid();
    var conversationId = Guid.NewGuid();
    var creationNonce = command.ClientCreationId;
    if (creationNonce == Guid.Empty)
      return Task.FromResult<Result<PartyDto>>(ApiError.From(CommonErrorCode.ValidationFailed));
    var requestHash = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(command)));
    return db.ExecuteInTransactionAsync<Result<PartyDto>>(async () =>
    {
      await locks.LockProfileAsync(actor.Value, ct);
      var committed = await db.Parties.AsNoTracking().SingleOrDefaultAsync(x => x.HostId == actor &&
        (x.Id == partyId || (creationNonce != null && x.ClientCreationId == creationNonce)), ct);
      if (committed is not null)
      {
        if (creationNonce is not null && committed.CreationRequestHash != requestHash)
          return ApiError.From(CommonErrorCode.Conflict);
        return Dto(committed, await db.Conversations.AsNoTracking().Where(x => x.PartyId == committed.Id).Select(x => x.Id).SingleAsync(ct),
          PartyMemberState.Approved, clock.GetUtcNow());
      }
      var venue = command.VenueId is { } id
        ? await db.Venues.AsNoTracking().SingleOrDefaultAsync(x => x.Id == new VenueId(id) && x.IsActive, ct) : null;
      if (command.VenueId is not null && venue is null) return ApiError.From(CommonErrorCode.ValidationFailed);
      var zoneId = venue?.TimeZoneId ?? command.TimeZoneId;
      if (!TimeZoneInfo.TryFindSystemTimeZoneById(zoneId, out var zone)) return ApiError.From(CommonErrorCode.ValidationFailed);
      var start = Instant(command.Date, command.Time, zone);
      var end = command.EndDate is { } endDate && command.EndTime is { } endTime ? Instant(endDate, endTime, zone) : start?.AddHours(6);
      if (start is null || end is null || start <= clock.GetUtcNow() || end <= start)
        return ApiError.From(CommonErrorCode.ValidationFailed);
      if (!await Eligible(actor, command.Date, command.MinimumAge, command.MaximumAge, ct))
        return ApiError.From(PartiesErrorCode.AgeIneligible);
      var party = Party.Create(actor, command.Name, venue?.Id, venue?.Name ?? command.Location!,
        start.Value, end.Value, zoneId, command.Capacity, command.MinimumAge, command.MaximumAge, partyId, creationNonce, requestHash);
      var room = Conversation.ForParty(party.Id, conversationId);
      db.Parties.Add(party);
      db.PartyMembers.Add(PartyMember.Create(party.Id, actor, true));
      db.Conversations.Add(room);
      db.ConversationMembers.Add(ConversationMember.Join(room.Id, actor, 0));
      await db.SaveChangesAsync(ct);
      return Dto(party, room.Id, PartyMemberState.Approved, clock.GetUtcNow());
    }, ct, x => x.IsSuccess);
  }

  public async Task<Result<PartyDto>> ChangeAsync(UserId actor, ChangePartyCommand command, CancellationToken ct)
  {
    using var observation = CozyDiagnostics.StartSocial(CozyDiagnostics.SocialOperation.PartyAdmission, ct);
    observation.Outcome = "rejected";
    var host = await db.Parties.AsNoTracking().Where(x => x.Id == command.PartyId).Select(x => (UserId?)x.HostId).SingleOrDefaultAsync(ct);
    if (host is null) return ApiError.From(PartiesErrorCode.PartyNotFound);
    observation.Outcome = CozyDiagnostics.Error;
    var result = await db.ExecuteInTransactionAsync<Result<PartyDto>>(async () =>
    {
      var target = new UserId(command.TargetUserId ?? actor.Value);
      foreach (var id in new[] { host.Value.Value, actor.Value, target.Value }.Distinct().OrderBy(x => x.ToString("N"), StringComparer.Ordinal))
        await locks.LockProfileAsync(id, ct);
      await locks.LockAsync($"party:{command.PartyId:N}", ct);
      var party = await db.Parties.SingleAsync(x => x.Id == command.PartyId, ct);
      var room = await db.Conversations.SingleAsync(x => x.PartyId == party.Id, ct);
      await locks.LockAsync($"conversation:{room.Id:N}", ct);
      var ownerAction = command.Action is "approve" or "reject" or "end" or "cancel";
      if (ownerAction && actor != party.HostId) return ApiError.From(CommonErrorCode.Forbidden);
      if (command.Action is "end" or "cancel")
      {
        party.Close(command.Action == "cancel");
        await db.PartyMembers.Where(x => x.PartyId == party.Id && x.State == PartyMemberState.Pending)
          .ExecuteUpdateAsync(x => x.SetProperty(m => m.State, PartyMemberState.Expired), ct);
        await db.SaveChangesAsync(ct);
        return Dto(party, room.Id, PartyMemberState.Approved, clock.GetUtcNow());
      }
      var member = await db.PartyMembers.SingleOrDefaultAsync(x => x.PartyId == party.Id && x.UserId == target, ct);
      var now = clock.GetUtcNow();
      var open = party.State == PartyState.Open && party.EndsAt > now;
      var eventDay = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(party.StartsAt, TimeZoneInfo.FindSystemTimeZoneById(party.TimeZoneId)).DateTime);
      if (command.Action == "request")
      {
        if (!open) return ApiError.From(PartiesErrorCode.PartyClosed);
        if (member?.State is PartyMemberState.Pending or PartyMemberState.Approved)
          return Dto(party, room.Id, member.State, now);
        if (party.ApprovedCount >= party.Capacity) return ApiError.From(PartiesErrorCode.PartyFull);
        if (!await Eligible(target, eventDay, party.MinimumAge, party.MaximumAge, ct) ||
            !await Eligible(party.HostId, eventDay, party.MinimumAge, party.MaximumAge, ct))
          return ApiError.From(PartiesErrorCode.AgeIneligible);
        if (await Blocked(target, party.HostId, ct)) return ApiError.From(CommonErrorCode.Forbidden);
        if (member is null) db.PartyMembers.Add(member = PartyMember.Create(party.Id, target));
        else member.Change(PartyMemberState.Pending);
      }
      else if (command.Action == "approve")
      {
        if (!open) return ApiError.From(PartiesErrorCode.PartyClosed);
        if (member?.State == PartyMemberState.Approved) return Dto(party, room.Id, PartyMemberState.Approved, now);
        if (member?.State != PartyMemberState.Pending) return ApiError.From(CommonErrorCode.ValidationFailed);
        if (party.ApprovedCount >= party.Capacity) return ApiError.From(PartiesErrorCode.PartyFull);
        if (!await Eligible(target, eventDay, party.MinimumAge, party.MaximumAge, ct) ||
            !await Eligible(party.HostId, eventDay, party.MinimumAge, party.MaximumAge, ct))
          return ApiError.From(PartiesErrorCode.AgeIneligible);
        if (await Blocked(target, party.HostId, ct)) return ApiError.From(CommonErrorCode.Forbidden);
        party.Admit();
        member.Change(PartyMemberState.Approved);
        var grant = await db.ConversationMembers.SingleOrDefaultAsync(x => x.ConversationId == room.Id && x.UserId == target, ct);
        if (grant is null) db.ConversationMembers.Add(ConversationMember.Join(room.Id, target, room.LastSequence));
        else grant.Reactivate(room.LastSequence);
      }
      else if (command.Action is "withdraw" or "reject")
      {
        if (member is null) return ApiError.From(CommonErrorCode.ValidationFailed);
        var next = command.Action == "withdraw" ? PartyMemberState.Withdrawn : PartyMemberState.Rejected;
        if (member.State != next && member.State != PartyMemberState.Pending) return ApiError.From(CommonErrorCode.ValidationFailed);
        member.Change(next);
      }
      else if (command.Action == "leave")
      {
        if (target == party.HostId) return ApiError.From(CommonErrorCode.Forbidden);
        if (member?.State == PartyMemberState.Left) return Dto(party, room.Id, member.State, now);
        if (member?.State != PartyMemberState.Approved) return ApiError.From(CommonErrorCode.ValidationFailed);
        var grant = await db.ConversationMembers.FromSqlInterpolated(
          $"SELECT * FROM conversation_members WHERE conversation_id = {room.Id} AND user_id = {target.Value} FOR UPDATE").SingleAsync(ct);
        grant.Revoke();
        member.Change(PartyMemberState.Left);
        party.Remove();
        db.ChatOutbox.Add(ChatOutbox.AccessRevoked(room.Id, target, room.LastSequence, now, MediaTraceContext.FormatCurrent()));
      }
      await db.SaveChangesAsync(ct);
      var own = target == actor ? member?.State : (await db.PartyMembers.AsNoTracking().SingleOrDefaultAsync(x => x.PartyId == party.Id && x.UserId == actor, ct))?.State;
      return Dto(party, room.Id, own, now);
    }, ct, x => x.IsSuccess);
    observation.Outcome = result.IsSuccess ? "accepted" : "rejected";
    return result;
  }

  private async Task<bool> Eligible(UserId user, DateOnly day, int min, int? max, CancellationToken ct)
  {
    var dob = await db.UserProfiles.AsNoTracking().Where(x => x.UserId == user).Select(x => x.BirthDate).SingleOrDefaultAsync(ct);
    return dob is { } date && date <= day && PartyAgePolicy.Eligible(date, day, min, max);
  }
  private Task<bool> Blocked(UserId a, UserId b, CancellationToken ct) => db.UserBlocks.AsNoTracking()
    .AnyAsync(x => (x.BlockerId == a && x.BlockedId == b) || (x.BlockerId == b && x.BlockedId == a), ct);
  private static DateTimeOffset? Instant(DateOnly date, TimeOnly time, TimeZoneInfo zone)
  {
    var local = date.ToDateTime(time, DateTimeKind.Unspecified);
    // Ambiguous wall times require an explicit choice not supplied by this simple form.
    return zone.IsInvalidTime(local) || zone.IsAmbiguousTime(local) ? null : new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, zone));
  }
  internal static PartyDto Dto(Party party, Guid room, PartyMemberState? own, DateTimeOffset now) =>
    new(party.Id, party.HostId.Value, room, party.Name, party.VenueId?.Value, party.Location, party.StartsAt,
      party.EndsAt, party.TimeZoneId, party.Capacity, party.ApprovedCount, party.MinimumAge, party.MaximumAge,
      (party.State == PartyState.Open && party.EndsAt <= now ? PartyState.Ended : party.State).ToString(),
      (own == PartyMemberState.Pending && (party.State != PartyState.Open || party.EndsAt <= now) ? PartyMemberState.Expired : own)?.ToString(), party.Version);
}
