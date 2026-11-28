namespace Cozy.Domain.Features.Parties;

using Cozy.Domain.Common;
using Cozy.Domain.Features.Identity;
using Cozy.Domain.Features.Venues;

public enum PartyState { Open, Ended, Cancelled }
public enum PartyMemberState { Pending, Approved, Rejected, Withdrawn, Left, Expired }

public sealed class Party
{
  public Guid Id { get; private set; }
  public Guid? ClientCreationId { get; private set; }
  public string CreationRequestHash { get; private set; } = "";
  public UserId HostId { get; private set; }
  public string Name { get; private set; } = "";
  public VenueId? VenueId { get; private set; }
  public string Location { get; private set; } = "";
  public DateTimeOffset StartsAt { get; private set; }
  public DateTimeOffset EndsAt { get; private set; }
  public string TimeZoneId { get; private set; } = "";
  public long Capacity { get; private set; }
  public long ApprovedCount { get; private set; }
  public int MinimumAge { get; private set; }
  public int? MaximumAge { get; private set; }
  public PartyState State { get; private set; }
  public long Version { get; private set; }

  public static Party Create(UserId host, string name, VenueId? venue, string location,
    DateTimeOffset start, DateTimeOffset end, string zone, long capacity, int minimumAge, int? maximumAge,
    Guid? id = null, Guid? clientCreationId = null, string creationRequestHash = "")
  {
    if (host.Value == Guid.Empty || string.IsNullOrWhiteSpace(name) || name.Trim().Length > 100 ||
        string.IsNullOrWhiteSpace(location) || location.Trim().Length > 300 ||
        capacity < 2 || minimumAge < 20 || maximumAge < minimumAge || end <= start || id == Guid.Empty ||
        clientCreationId == Guid.Empty || (clientCreationId is not null && (creationRequestHash.Length != 64 ||
          creationRequestHash.Any(c => !char.IsAsciiHexDigit(c)))))
      throw new DomainException("party_invalid", "The party settings are invalid.");
    return new()
    {
      Id = id ?? Guid.NewGuid(), ClientCreationId = clientCreationId, CreationRequestHash = creationRequestHash,
      HostId = host, Name = name.Trim(), VenueId = venue, Location = location.Trim(),
      StartsAt = TimestampPrecision.TruncateToMicroseconds(start.ToUniversalTime()), EndsAt = TimestampPrecision.TruncateToMicroseconds(end.ToUniversalTime()),
      TimeZoneId = zone, Capacity = capacity, ApprovedCount = 1, MinimumAge = minimumAge, MaximumAge = maximumAge
    };
  }

  public void Admit()
  {
    if (ApprovedCount >= Capacity) throw new DomainException("party_full", "The party is full.");
    ApprovedCount = checked(ApprovedCount + 1);
    Version = checked(Version + 1);
  }

  public void Remove()
  {
    if (ApprovedCount <= 1) throw new DomainException("party_invalid", "The host must remain.");
    ApprovedCount--;
    Version = checked(Version + 1);
  }

  public void Close(bool cancel)
  {
    if (State != PartyState.Open) return;
    State = cancel ? PartyState.Cancelled : PartyState.Ended;
    Version = checked(Version + 1);
  }
}

public sealed class PartyMember
{
  public Guid PartyId { get; private set; }
  public UserId UserId { get; private set; }
  public PartyMemberState State { get; private set; }
  public static PartyMember Create(Guid party, UserId user, bool host = false) =>
    new() { PartyId = party, UserId = user, State = host ? PartyMemberState.Approved : PartyMemberState.Pending };
  public void Change(PartyMemberState state) => State = state;
}
