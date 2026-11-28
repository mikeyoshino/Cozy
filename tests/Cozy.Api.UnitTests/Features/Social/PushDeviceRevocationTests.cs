namespace Cozy.Api.UnitTests.Features.Social;

using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Chat;
using Cozy.Domain.Features.Chat;
using Cozy.Infrastructure;
using Cozy.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static ChatTestFixture;

public sealed class PushDeviceRevocationTests
{
  [Fact]
  public async Task Removal_before_registration_persists_secret_owner_and_highest_revision_without_trusting_id_alone()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    await using var db = f.Database.Open();
    var type = typeof(DependencyInjection).Assembly.GetType("Cozy.Infrastructure.Features.Push.PostgresPushDeviceRevocation");
    Assert.NotNull(type);
    var source = Activator.CreateInstance(type, db, new PostgresSocialTransactionLocks(db))!;
    var method = type.GetMethod("RemoveAsync")!;
    var installation = Guid.NewGuid();
    var secret = new string('s', 48);
    async Task<Result<OperationReceipt>> Remove(Guid actor, string proof, long revision) =>
      await (Task<Result<OperationReceipt>>)method.Invoke(source, [actor, installation, proof, revision, Ct])!;
    Success(await Remove(f.B.Id.Value, secret, 7));
    Assert.True((await Remove(f.B.Id.Value, secret, 7)).IsSuccess);
    Assert.Equal(2101, (await Remove(f.B.Id.Value, new string('x', 48), 8)).Error!.Code);
    Assert.Equal(2101, (await Remove(f.Stranger.Id.Value, secret, 8)).Error!.Code);
    Assert.Equal(2101, (await Remove(f.B.Id.Value, secret, 6)).Error!.Code);
    var tombstone = await db.Set<SocialPushDevice>().AsNoTracking().SingleAsync(Ct);
    Assert.Equal(7, tombstone.Revision);
    Assert.False(tombstone.PermissionGranted);
    Assert.Equal(f.B.Id, tombstone.UserId);
    Assert.Equal(64, tombstone.SecretHash.Length);
  }
}
