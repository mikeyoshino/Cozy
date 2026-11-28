namespace Cozy.Api.UnitTests.Features.Social;

using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Parties;
using Cozy.Domain.Features.Identity;
using Cozy.Domain.Features.Profiles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static ChatTestFixture;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Cozy.Api.Features.Identity;
using Cozy.Contracts.Features.Identity.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

public sealed class PartyAdmissionTests
{
  [Fact]
  public async Task Real_HTTP_members_and_requests_are_distinct_actions_and_preserve_path_selected_query_semantics()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    await Profiles(f);
    var party = Success(await Create(f, f.A, 2));
    Success(await Action(f, f.B, party.Id, "request"));
    Success(await Action(f, f.Stranger, party.Id, "request"));
    using var host = new WebApplicationFactory<IdentityController>().WithWebHostBuilder(builder =>
    {
      builder.UseEnvironment("Production");
      builder.UseSetting("ConnectionStrings:Cozy", f.Database.ConnectionString);
      builder.UseSetting("Jwt:Key", "cozy-party-http-test-key-at-least-thirty-two-bytes-long");
      builder.UseSetting("Jwt:Issuer", "cozy-party-test");
      builder.UseSetting("Jwt:Audience", "cozy");
      builder.ConfigureServices(services => services.AddSingleton<TimeProvider>(f.Database.Clock));
    });
    using var client = host.CreateClient();
    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
      host.Services.GetRequiredService<Cozy.Application.Abstractions.ITokenService>().CreateAccessToken(f.A));
    var members = (await client.GetFromJsonAsync<ApiResponse<PartyMemberPage>>($"api/v1/parties/{party.Id}/members?requests=true", Ct))!.Data!;
    Assert.Equal(f.A.Id.Value, Assert.Single(members.Items).UserId);
    var requests = (await client.GetFromJsonAsync<ApiResponse<PartyMemberPage>>($"api/v1/parties/{party.Id}/requests?requests=false", Ct))!.Data!;
    Assert.Equal(new[] { f.B.Id.Value, f.Stranger.Id.Value }.Order(), requests.Items.Select(x => x.UserId).Order());
    foreach (var route in new[] { "members", "requests" })
    {
      using var mismatch = await client.GetAsync($"api/v1/parties/{party.Id}/{route}?partyId={Guid.NewGuid()}", Ct);
      Assert.Equal(HttpStatusCode.BadRequest, mismatch.StatusCode);
      using var emptyCursor = await client.GetAsync($"api/v1/parties/{party.Id}/{route}?cursor=", Ct);
      Assert.Equal(HttpStatusCode.BadRequest, emptyCursor.StatusCode);
    }
    using var reject = await client.PostAsJsonAsync($"api/v1/parties/{party.Id}/requests/{f.Stranger.Id.Value}/reject", new { }, Ct);
    Assert.Equal(HttpStatusCode.OK, reject.StatusCode);
    requests = (await client.GetFromJsonAsync<ApiResponse<PartyMemberPage>>($"api/v1/parties/{party.Id}/requests", Ct))!.Data!;
    Assert.Equal(f.B.Id.Value, Assert.Single(requests.Items).UserId);
  }

  [Fact]
  public async Task Real_HTTP_approval_and_end_routes_do_not_use_reserved_MVC_action_parameters()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    await Profiles(f);
    using var host = new WebApplicationFactory<IdentityController>().WithWebHostBuilder(builder =>
    {
      builder.UseEnvironment("Production");
      builder.UseSetting("ConnectionStrings:Cozy", f.Database.ConnectionString);
      builder.UseSetting("Jwt:Key", "cozy-party-http-test-key-at-least-thirty-two-bytes-long");
      builder.UseSetting("Jwt:Issuer", "cozy-party-test");
      builder.UseSetting("Jwt:Audience", "cozy");
      builder.ConfigureServices(services => services.AddSingleton<TimeProvider>(f.Database.Clock));
    });
    using var client = host.CreateClient();
    async Task Login(User user)
    {
      using var response = await client.PostAsJsonAsync("api/v1/auth/email/login", new LoginEmailCommand(user.Email!, "long password"), Ct);
      Assert.Equal(HttpStatusCode.OK, response.StatusCode);
      var session = (await response.Content.ReadFromJsonAsync<ApiResponse<AuthSessionResponse>>(Ct))!.Data!;
      client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
    }
    var party = Success(await Create(f, f.A, 2));
    await Login(f.B);
    using var request = await client.PostAsJsonAsync($"api/v1/parties/{party.Id}/requests", new { }, Ct);
    Assert.Equal(HttpStatusCode.OK, request.StatusCode);
    await Login(f.A);
    using var approve = await client.PostAsJsonAsync($"api/v1/parties/{party.Id}/requests/{f.B.Id.Value}/approve", new { }, Ct);
    Assert.Equal(HttpStatusCode.OK, approve.StatusCode);
    Assert.Equal(2L, (await approve.Content.ReadFromJsonAsync<ApiResponse<PartyDto>>(Ct))!.Data!.ApprovedCount);
    using var end = await client.PostAsJsonAsync($"api/v1/parties/{party.Id}/end", new { }, Ct);
    Assert.Equal(HttpStatusCode.OK, end.StatusCode);
    Assert.Equal("Ended", (await end.Content.ReadFromJsonAsync<ApiResponse<PartyDto>>(Ct))!.Data!.State);
  }

  [Fact]
  public async Task Last_seat_is_atomic_pending_cannot_chat_host_cannot_leave_and_ending_keeps_history()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    await Profiles(f);
    var party = Success(await Create(f, f.A, 2));
    Assert.Equal(1L, party.ApprovedCount);
    Success(await Action(f, f.B, party.Id, "request"));
    Success(await Action(f, f.Stranger, party.Id, "request"));
    Assert.False((await f.Send(f.B, party.ConversationId, Guid.NewGuid())).IsSuccess);
    var results = await Task.WhenAll(Action(f, f.A, party.Id, "approve", f.B.Id.Value),
      Action(f, f.A, party.Id, "approve", f.Stranger.Id.Value));
    Assert.Equal(1, results.Count(x => x.IsSuccess));
    var admitted = results[0].IsSuccess ? f.B : f.Stranger;
    var saved = Success(await f.Send(admitted, party.ConversationId, Guid.NewGuid(), "approved"));
    Assert.False((await Action(f, f.A, party.Id, "leave")).IsSuccess);
    var ended = Success(await Action(f, f.A, party.Id, "end"));
    Assert.Equal("Ended", ended.State);
    Assert.False((await Action(f, f.B, party.Id, "request")).IsSuccess);
    await using var db = f.Database.Open();
    Assert.True(await db.ChatMessages.AnyAsync(x => x.Id == saved.Id, Ct));
    Assert.True(await db.ConversationMembers.AnyAsync(x => x.ConversationId == party.ConversationId && x.UserId == admitted.Id && x.Active, Ct));
  }

  [Fact]
  public async Task Approval_revalidates_private_DOB_and_capacity_has_no_product_maximum()
  {
    await using var f = await ChatTestFixture.CreateAsync();
    await Profiles(f);
    var party = Success(await Create(f, f.A, long.MaxValue));
    Assert.Equal(long.MaxValue, party.Capacity);
    Success(await Action(f, f.B, party.Id, "request"));
    await using var db = f.Database.Open();
    await db.Database.ExecuteSqlInterpolatedAsync(
      $"UPDATE user_profiles SET birth_date = {DateOnly.FromDateTime(f.Database.Clock.Now.DateTime).AddYears(-19)} WHERE user_id = {f.B.Id.Value}", Ct);
    Assert.Equal(2003, (await Action(f, f.A, party.Id, "approve", f.B.Id.Value)).Error!.Code);
    Success(await Action(f, f.B, party.Id, "withdraw"));
  }

  private static async Task Profiles(ChatTestFixture f)
  {
    await using var db = f.Database.Open();
    foreach (var user in new[] { f.A, f.B, f.Stranger })
    {
      var profile = UserProfile.Create(user.Id);
      profile.Update("", new DateOnly(1990, 1, 1), 0, DateOnly.FromDateTime(f.Database.Clock.Now.DateTime));
      db.Add(profile);
    }
    await db.SaveChangesAsync(Ct);
  }

  private static Task<Result<PartyDto>> Create(ChatTestFixture f, User actor, long capacity) =>
    Send(f, actor, "CreateParty.CreatePartyCommand", "Tonight together", null, "Thonglor",
      DateOnly.FromDateTime(f.Database.Clock.Now.AddDays(1).DateTime), new TimeOnly(20, 0),
      null, null, capacity, 20, null, "Asia/Bangkok");

  private static Task<Result<PartyDto>> Action(ChatTestFixture f, User actor, Guid party, string action, Guid? target = null) =>
    Send(f, actor, "ChangeParty.ChangePartyCommand", party, action, target);

  private static async Task<Result<PartyDto>> Send(ChatTestFixture f, User actor, string name, params object?[] args)
  {
    var type = typeof(PartyDto).Assembly.GetType($"Cozy.Contracts.Features.Parties.{name}");
    Assert.NotNull(type);
    using var provider = f.Provider(actor);
    using var scope = provider.CreateScope();
    return await Dispatch<PartyDto>(scope.ServiceProvider, Activator.CreateInstance(type, args)!);
  }
}
