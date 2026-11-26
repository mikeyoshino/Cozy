namespace Cozy.Contracts.Club;

/// <summary>Any one listed permission grants access to the named operation at the current venue.</summary>
public static class ClubPermissionGroups
{
  public static IReadOnlyList<ClubPermission> ArtistCatalogReader { get; } =
  [
    ClubPermission.ScheduleView,
    ClubPermission.ArtistsManage
  ];

  public static IReadOnlyList<ClubPermission> TicketCatalogReader { get; } =
  [
    ClubPermission.InventoryManage,
    ClubPermission.PromotionsManage,
    ClubPermission.FlashDealsView,
    ClubPermission.FlashDealsActivate
  ];

  public static IReadOnlyList<ClubPermission> PromotionReader { get; } =
  [
    ClubPermission.PromotionsManage,
    ClubPermission.FlashDealsView,
    ClubPermission.FlashDealsActivate
  ];

  public static IReadOnlyList<ClubPermission> DealReader { get; } =
  [
    ClubPermission.PromotionsManage,
    ClubPermission.FlashDealsView,
    ClubPermission.FlashDealsActivate,
    ClubPermission.FlashDealsStop
  ];

  public static IReadOnlyList<ClubPermission> DealResumeOperator { get; } =
  [
    ClubPermission.PromotionsManage,
    ClubPermission.FlashDealsActivate
  ];

  public static IReadOnlyList<ClubPermission> DealStopOperator { get; } =
  [
    ClubPermission.PromotionsManage,
    ClubPermission.FlashDealsStop
  ];

  public static IReadOnlyList<ClubPermission> BenefitDeskOperator { get; } =
  [
    ClubPermission.BenefitsVerify,
    ClubPermission.BenefitsRedeem
  ];
}
