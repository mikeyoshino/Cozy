namespace Cozy.Api.Features.Parties;

using Cozy.Contracts.Features.Parties;
using Cozy.Contracts.Features.Parties.CreateParty;
using Cozy.Contracts.Features.Parties.ChangeParty;
using Cozy.Contracts.Features.Parties.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[ApiController, Authorize]
public sealed class PartiesController(ISender sender) : ApiControllerBase
{
  [HttpPost(CreatePartyCommand.RouteTemplate)]
  [EndpointName(CreatePartyCommand.RouteName)]
  public async Task<IActionResult> Create([FromBody] CreatePartyCommand command, CancellationToken ct) => ToActionResult(await sender.Send(command, ct));
  [HttpGet(ListPartiesQuery.RouteTemplate)]
  [EndpointName(ListPartiesQuery.RouteName)]
  public async Task<IActionResult> List([FromQuery] ListPartiesQuery query, CancellationToken ct)
  {
    if (query.Cursor is null && Request.Query.ContainsKey("cursor")) query = query with { Cursor = "" };
    return ToActionResult(await sender.Send(query, ct));
  }
  [HttpGet(GetPartyQuery.RouteTemplate)]
  [EndpointName(GetPartyQuery.RouteName)]
  public async Task<IActionResult> Get(Guid partyId, CancellationToken ct) => ToActionResult(await sender.Send(new GetPartyQuery(partyId), ct));
  [HttpGet(GetPartyMembersQuery.RouteTemplate)]
  [EndpointName(GetPartyMembersQuery.RouteName)]
  public Task<IActionResult> Members(Guid partyId, [FromQuery] GetPartyMembersQuery query, CancellationToken ct) =>
    GetMembers(partyId, query, false, ct);
  [HttpGet(GetPartyMembersQuery.RequestsRouteTemplate)]
  [EndpointName(GetPartyMembersQuery.RequestsRouteName)]
  public Task<IActionResult> Requests(Guid partyId, [FromQuery] GetPartyMembersQuery query, CancellationToken ct) =>
    GetMembers(partyId, query, true, ct);

  private async Task<IActionResult> GetMembers(Guid partyId, GetPartyMembersQuery query, bool requests, CancellationToken ct)
  {
    if (query.PartyId != Guid.Empty && query.PartyId != partyId) return ToActionResult<PartyMemberPage>(ApiError.From(CommonErrorCode.ValidationFailed));
    if (query.Cursor is null && Request.Query.ContainsKey("cursor")) query = query with { Cursor = "" };
    return ToActionResult(await sender.Send(query with { PartyId = partyId, Requests = requests }, ct));
  }
  [HttpPost(ChangePartyCommand.RequestRouteTemplate)]
  [EndpointName(ChangePartyCommand.RequestRouteName)]
  public async Task<IActionResult> RequestMembership(Guid partyId, CancellationToken ct) => ToActionResult(await sender.Send(new ChangePartyCommand(partyId, "request"), ct));
  [HttpPost(ChangePartyCommand.DecisionRouteTemplate)]
  [EndpointName(ChangePartyCommand.DecisionRouteName)]
  public async Task<IActionResult> Decide(Guid partyId, Guid userId, string operation, CancellationToken ct)
  {
    if (operation is not ("approve" or "reject")) return ToActionResult<PartyDto>(ApiError.From(CommonErrorCode.ValidationFailed));
    return ToActionResult(await sender.Send(new ChangePartyCommand(partyId, operation, userId), ct));
  }
  [HttpPost(ChangePartyCommand.RouteTemplate)]
  [EndpointName(ChangePartyCommand.RouteName)]
  public async Task<IActionResult> Change(Guid partyId, string operation, CancellationToken ct)
  {
    if (operation is not ("withdraw" or "leave" or "end" or "cancel")) return ToActionResult<PartyDto>(ApiError.From(CommonErrorCode.ValidationFailed));
    return ToActionResult(await sender.Send(new ChangePartyCommand(partyId, operation), ct));
  }
}
