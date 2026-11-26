namespace Cozy.Club.Api.Features.Promotions;

using Cozy.Contracts.Common;
using Cozy.Contracts.Features.Promotions;
using Cozy.Infrastructure.Features.Promotions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

[Authorize]
[ApiController]
[Route("api/v1/club/venues/{venueId:guid}")]
public sealed class CommerceController(CommerceService service) : ControllerBase
{
  [HttpGet("inventory")]
  [EndpointName("ClubInventory")]
  public async Task<ApiResponse<InventoryItem[]>> Inventory(Guid venueId, CancellationToken ct, bool currentOnly = false, DateOnly? from = null, DateOnly? to = null)
  {
    return ApiResponse<InventoryItem[]>.Ok(await service.Inventory(venueId, ct, currentOnly, from, to));
  }

  [HttpPost("inventory")]
  [EndpointName("ClubCreateInventory")]
  public async Task<ApiResponse<InventoryItem>> CreateInventory(Guid venueId, InventoryInput input, CancellationToken ct)
  {
    return ApiResponse<InventoryItem>.Ok(await service.SaveInventory(venueId, null, input, ct));
  }

  [HttpPut("inventory/{id:guid}")]
  [EndpointName("ClubEditInventory")]
  public async Task<ApiResponse<InventoryItem>> EditInventory(Guid venueId, Guid id, InventoryInput input, CancellationToken ct)
  {
    return ApiResponse<InventoryItem>.Ok(await service.SaveInventory(venueId, id, input, ct));
  }

  [HttpGet("inventory/ticket-types")]
  [EndpointName("ClubTicketOptions")]
  public async Task<ApiResponse<TicketOption[]>> TicketOptions(Guid venueId, CancellationToken ct)
  {
    return ApiResponse<TicketOption[]>.Ok(await service.Tickets(venueId, ct));
  }

  [HttpGet("promotions/sponsors")]
  [EndpointName("ClubSponsorOptions")]
  public async Task<ApiResponse<SponsorOption[]>> SponsorOptions(Guid venueId, CancellationToken ct)
  {
    return ApiResponse<SponsorOption[]>.Ok(await service.Sponsors(venueId, ct));
  }

  [HttpGet("promotions")]
  [EndpointName("ClubPromotions")]
  public async Task<ApiResponse<PromotionItem[]>> Promotions(Guid venueId, CancellationToken ct)
  {
    return ApiResponse<PromotionItem[]>.Ok(await service.Promotions(venueId, ct));
  }

  [HttpPost("promotions")]
  [EndpointName("ClubCreatePromotion")]
  public async Task<ApiResponse<PromotionItem>> CreatePromotion(Guid venueId, PromotionInput input, CancellationToken ct)
  {
    return ApiResponse<PromotionItem>.Ok(await service.SavePromotion(venueId, null, input, ct));
  }

  [HttpPut("promotions/{id:guid}")]
  [EndpointName("ClubEditPromotion")]
  public async Task<ApiResponse<PromotionItem>> EditPromotion(Guid venueId, Guid id, PromotionInput input, CancellationToken ct)
  {
    return ApiResponse<PromotionItem>.Ok(await service.SavePromotion(venueId, id, input, ct));
  }

  [HttpGet("flash-deals")]
  [EndpointName("ClubDeals")]
  public async Task<ApiResponse<DealItem[]>> Deals(Guid venueId, CancellationToken ct)
  {
    return ApiResponse<DealItem[]>.Ok(await service.Deals(venueId, ct));
  }

  [HttpPost("flash-deals/preview")]
  [EndpointName("ClubPreview")]
  public async Task<ApiResponse<DealItem>> Preview(Guid venueId, ActivateOffer input, CancellationToken ct)
  {
    return ApiResponse<DealItem>.Ok(await service.Activate(venueId, input, true, ct));
  }

  [HttpPost("flash-deals/activate")]
  [EndpointName("ClubActivate")]
  public async Task<ApiResponse<DealItem>> Activate(Guid venueId, ActivateOffer input, CancellationToken ct)
  {
    return ApiResponse<DealItem>.Ok(await service.Activate(venueId, input, false, ct));
  }

  [HttpPost("flash-deals/{id:guid}/pause")]
  [EndpointName("ClubPause")]
  public async Task<ApiResponse<DealItem>> Pause(Guid venueId, Guid id, ChangeDeal input, CancellationToken ct)
  {
    return ApiResponse<DealItem>.Ok(await service.Change(venueId, id, "pause", input, ct));
  }

  [HttpPost("flash-deals/{id:guid}/resume")]
  [EndpointName("ClubResume")]
  public async Task<ApiResponse<DealItem>> Resume(Guid venueId, Guid id, ChangeDeal input, CancellationToken ct)
  {
    return ApiResponse<DealItem>.Ok(await service.Change(venueId, id, "resume", input, ct));
  }

  [HttpPost("flash-deals/{id:guid}/end")]
  [EndpointName("ClubEnd")]
  public async Task<ApiResponse<DealItem>> End(Guid venueId, Guid id, ChangeDeal input, CancellationToken ct)
  {
    return ApiResponse<DealItem>.Ok(await service.Change(venueId, id, "end", input, ct));
  }

  [HttpPost("redemptions/verify")]
  [EndpointName("ClubVerifyBenefit")]
  public async Task<ApiResponse<BenefitInfo>> VerifyBenefit(Guid venueId, BenefitCode input, CancellationToken ct)
  {
    return ApiResponse<BenefitInfo>.Ok(await service.FindBenefit(venueId, input, false, ct));
  }

  [HttpPost("redemptions")]
  [EndpointName("ClubRedeemBenefit")]
  public async Task<ApiResponse<BenefitInfo>> RedeemBenefit(Guid venueId, BenefitCode input, CancellationToken ct)
  {
    return ApiResponse<BenefitInfo>.Ok(await service.FindBenefit(venueId, input, true, ct));
  }

  [HttpGet("reports")]
  [EndpointName("ClubReports")]
  public async Task<ApiResponse<DealReport[]>> Reports(Guid venueId, DateTimeOffset? from, DateTimeOffset? until, CancellationToken ct)
  {
    return ApiResponse<DealReport[]>.Ok(await service.Reports(venueId, from, until, ct));
  }
}
