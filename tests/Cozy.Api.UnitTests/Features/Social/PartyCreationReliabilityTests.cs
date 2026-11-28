namespace Cozy.Api.UnitTests.Features.Social;

using System.Data.Common;
using Cozy.Contracts.Features.Parties.CreateParty;
using Cozy.Domain.Features.Profiles;
using Cozy.Infrastructure.Features.Parties;
using Cozy.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;
using static ChatTestFixture;

public sealed class PartyCreationReliabilityTests
{
  [Fact]
  public async Task Replaying_same_client_creation_nonce_returns_existing_party()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    await using var db = f.Database.Open();
    var profile = UserProfile.Create(f.A.Id);
    profile.Update("", new DateOnly(1990, 1, 1), 0, new DateOnly(2026, 11, 26));
    db.Add(profile);
    await db.SaveChangesAsync(Ct);
    var command = Command() with { ClientCreationId = Guid.NewGuid() };
    var commands = new PostgresPartyCommands(db, new PostgresSocialTransactionLocks(db), f.Database.Clock);
    var first = Success(await commands.CreateAsync(f.A.Id, command, Ct));
    var replay = Success(await commands.CreateAsync(f.A.Id, command, Ct));
    Assert.Equal(first.Id, replay.Id);
    Assert.Equal(first.ConversationId, replay.ConversationId);
    Assert.Equal(1, await db.Parties.CountAsync(Ct));
    Assert.Equal(1, await db.PartyMembers.CountAsync(Ct));
    Assert.Equal(104, (await commands.CreateAsync(f.A.Id, command with { Name = "Different intent" }, Ct)).Error!.Code);
  }

  [Fact]
  public async Task Lost_commit_acknowledgement_recovers_one_party_host_membership_and_chat()
  {
    var fault = new LostAcknowledgement();
    await using var f = await ChatTestFixture.CreateAsync(fault);
    await using var db = f.Database.Open();
    var profile = UserProfile.Create(f.A.Id);
    profile.Update("", new DateOnly(1990, 1, 1), 0, new DateOnly(2026, 11, 26));
    db.Add(profile);
    await db.SaveChangesAsync(Ct);
    fault.Armed = true;
    var commands = new PostgresPartyCommands(db, new PostgresSocialTransactionLocks(db), f.Database.Clock);
    var result = Success(await commands.CreateAsync(f.A.Id, Command(), Ct));
    Assert.True(fault.Triggered);
    await using var observer = f.Database.Open();
    Assert.Equal(1, await observer.Parties.CountAsync(Ct));
    Assert.Equal(result.Id, (await observer.Parties.SingleAsync(Ct)).Id);
    Assert.Equal(1, await observer.PartyMembers.CountAsync(Ct));
    Assert.Equal(1, await observer.Conversations.CountAsync(Ct));
    Assert.Equal(1, await observer.ConversationMembers.CountAsync(Ct));
  }

  private static CreatePartyCommand Command() => new("Retry safe", null, "Thonglor", new DateOnly(2026, 11, 27),
    new TimeOnly(20, 0), null, null, 20);

  private sealed class LostAcknowledgement : DbTransactionInterceptor
  {
    public bool Armed { get; set; }
    public bool Triggered { get; private set; }
    public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData data, CancellationToken ct = default)
    {
      if (Armed && !Triggered)
      {
        Triggered = true;
        throw new TimeoutException("Simulated lost PostgreSQL commit acknowledgement.");
      }
      return Task.CompletedTask;
    }
  }
}
