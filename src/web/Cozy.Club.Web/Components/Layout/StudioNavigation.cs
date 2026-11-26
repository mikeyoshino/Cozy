namespace Cozy.Club.Web.Components.Layout;

internal sealed record StudioLink(string Key, string TitleKey, string? Href = null, bool IsPreview = false)
{
  public string? NavigationHref => IsPreview ? null : Href;
}
internal sealed record StudioGroup(string Icon, string TitleKey, StudioLink[] Links);

internal static class StudioNavigation
{
  public static readonly StudioGroup[] Groups =
  [
      new("home", "Tonight", []),
        new("grid", "TablesAndBookings", [
            new("floor", "LiveFloorPlan", ClubSignIn.StudioHome),
            new("reservations", "Reservations", "/studio/reservations"),
            new("walkin", "WalkIns"),
            new("waitlist", "Waitlist"),
            new("editor", "TablesZonesSessions", "/studio/inventory"),
            new("nights", "BkPublishNight", "/studio/booking-nights"),
            new("rules", "BookingRules", "/studio/rules"),
        ]),
        new("calendar", "EventsAndArtists", [
            new("calendar", "PerformanceCalendar", "/studio/calendar"),
            new("events", "AllEvents"),
            new("artists", "Artists", "/studio/artists"),
            new("shows", "ShowDetails"),
        ]),
        new("ticket", "TicketsAndEntry", [
            new("tickettypes", "TicketTypes", "/studio/ticket-types"),
            new("tickets", "TicketOrders"),
            new("scan", "CheckIn", "/studio/check-in"),
            new("attendees", "Attendees"),
            new("guests", "GuestList"),
        ]),
        new("megaphone", "PromotionsAndMarketing", [
            new("promos", "VenuePromotions", "/studio/promotions"),
            new("flash", "FlashDeals", "/studio/flash-deals"),
            new("coupons", "Redemptions", "/studio/redemptions"),
            new("boost", "PromoteOnRadar"),
            new("campaigns", "CampaignResults"),
        ]),
        new("users", "Customers", [
            new("customers", "CustomerList"),
            new("vip", "RegularsAndVip"),
            new("issues", "RequestsAndIssues"),
            new("messages", "CustomerNotifications"),
        ]),
        new("wallet", "Finance", [
            new("payments", "Payments"),
            new("verify", "BkCases", "/studio/payment-exceptions"),
            new("refunds", "Refunds"),
            new("payouts", "Payouts"),
            new("closing", "NightlyClose"),
            new("exports", "DocumentsAndExports"),
        ]),
        new("chart", "Reports", [
            new("report-tables", "BookingsAndTables"),
            new("report-tickets", "TicketSalesAndEntry"),
            new("report-discovery", "VenueDiscovery"),
            new("report-channels", "AcquisitionChannels"),
            new("report-promos", "PromotionsAndAds", "/studio/reports"),
            new("report-artists", "ArtistInterest"),
        ]),
        new("settings", "VenueAndTeam", [
            new("venue", "VenueProfile", "/studio/venue", IsPreview: true),
            new("hours", "HoursAndClosures", "/studio/hours"),
            new("staff", "StaffPermissions", "/studio/staff"),
            new("audit", "AuditHistory", "/studio/audit"),
            new("integrations", "Integrations"),
            new("plan", "HoseyPlan"),
        ]),
        new("box", "VenueOperations", [
            new("pos", "OrdersAndBills"),
            new("products", "ProductsAndMenu"),
            new("stock", "InventoryAndPurchasing"),
            new("bottles", "BottleStorage"),
            new("shifts", "StaffShifts"),
            new("artistpay", "ArtistFees"),
            new("expenses", "VenueExpenses"),
        ]),
    ];
}
