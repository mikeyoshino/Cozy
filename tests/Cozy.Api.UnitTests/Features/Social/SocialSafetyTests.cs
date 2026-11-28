namespace Cozy.Api.UnitTests.Features.Social;

using Cozy.Contracts.Features.Chat;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static ChatTestFixture;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cozy.Api.Features.Identity;
using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Identity.Authentication;
using Cozy.Contracts.Features.Chat.Safety;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

public sealed class SocialSafetyTests
{
  [Fact]
  public async Task Real_privileged_HTTP_claim_and_restrict_are_reachable_audited_and_block_future_sends()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    using var provider = f.Provider(f.B);
    using var scope = provider.CreateScope();
    var report = Success(await Dispatch<ModerationReportDto>(scope.ServiceProvider,
      new ReportUserCommand(f.A.Id.Value, room.Id, null, "harassment", "Review requested")));
    await using var db = f.Database.Open();
    await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE users SET role = 2 WHERE id = {f.Stranger.Id.Value}", Ct);
    using var host = new WebApplicationFactory<IdentityController>().WithWebHostBuilder(builder =>
    {
      builder.UseEnvironment("Production");
      builder.UseSetting("ConnectionStrings:Cozy", f.Database.ConnectionString);
      builder.UseSetting("Jwt:Key", "cozy-social-moderation-test-key-at-least-thirty-two-bytes-long");
      builder.UseSetting("Jwt:Issuer", "cozy-safety-test");
      builder.UseSetting("Jwt:Audience", "cozy");
      builder.ConfigureServices(services => services.AddSingleton<TimeProvider>(f.Database.Clock));
    });
    using var client = host.CreateClient();
    var admin = await db.Users.AsNoTracking().SingleAsync(x => x.Id == f.Stranger.Id, Ct);
    var token = host.Services.GetRequiredService<Cozy.Application.Abstractions.ITokenService>().CreateAccessToken(admin);
    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    using var claim = await client.PostAsJsonAsync($"api/v1/moderation/social/reports/{report.Id}/claim",
      new { expectedVersion = 0, reason = "Review claim" }, Ct);
    Assert.Equal(HttpStatusCode.OK, claim.StatusCode);
    using var restrict = await client.PostAsJsonAsync($"api/v1/moderation/social/reports/{report.Id}/restrict",
      new { expectedVersion = 1, reason = "Confirmed misuse" }, Ct);
    Assert.Equal(HttpStatusCode.OK, restrict.StatusCode);
    Assert.Equal(2, await db.Set<Cozy.Domain.Features.Feed.ModerationAudit>().CountAsync(x => x.TargetId == report.Id, Ct));
    Assert.False((await f.Send(f.A, room.Id, Guid.NewGuid())).IsSuccess);
  }

  [Fact]
  public async Task Reporting_does_not_require_reply_and_rejects_a_foreign_message()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    var message = Success(await f.Send(f.A, room.Id, Guid.NewGuid()));
    var type = typeof(ConversationDto).Assembly.GetType("Cozy.Contracts.Features.Chat.Safety.ReportUserCommand");
    Assert.NotNull(type);
    using var provider = f.Provider(f.B);
    using var scope = provider.CreateScope();
    var report = Success(await Dispatch<ModerationReportDto>(scope.ServiceProvider,
      Activator.CreateInstance(type, [f.A.Id.Value, room.Id, message.Id, "harassment", "Please review"])!));
    Assert.Equal("Open", report.State);
    Assert.Equal(f.B.Id.Value, report.ReporterId);
    Assert.False((await Dispatch<ModerationReportDto>(scope.ServiceProvider,
      Activator.CreateInstance(type, [f.A.Id.Value, room.Id, Guid.NewGuid(), "harassment", "Please review"])!)).IsSuccess);
  }

  [Fact]
  public async Task Block_without_reply_revokes_grants_and_emits_durable_private_revoke_for_both_users()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    var room = Success(await f.Start(f.A, f.B));
    Success(await f.Send(f.A, room.Id, Guid.NewGuid(), "introduction"));
    var type = typeof(ConversationDto).Assembly.GetType("Cozy.Contracts.Features.Chat.Safety.BlockUserCommand");
    Assert.NotNull(type);
    using var provider = f.Provider(f.B);
    using var scope = provider.CreateScope();
    Success(await Dispatch<OperationReceipt>(scope.ServiceProvider, Activator.CreateInstance(type, [f.A.Id.Value])!));
    Assert.False((await f.Send(f.A, room.Id, Guid.NewGuid())).IsSuccess);
    await using var db = f.Database.Open();
    Assert.True(await db.UserBlocks.AnyAsync(x => x.BlockerId == f.B.Id && x.BlockedId == f.A.Id, Ct));
    Assert.Equal(2, await db.ChatOutbox.CountAsync(x => x.Kind == Cozy.Domain.Features.Chat.ChatOutboxKind.AccessRevoked, Ct));
    Assert.False(await db.ConversationMembers.AnyAsync(x => x.ConversationId == room.Id && x.Active, Ct));
  }
}
