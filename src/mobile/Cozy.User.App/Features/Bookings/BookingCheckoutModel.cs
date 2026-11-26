namespace Cozy.User.App.Features.Bookings;

using System.Net.Mail;
using CommunityToolkit.Mvvm.ComponentModel;
using Cozy.Contracts.Features.Promotions;

/// <summary>Transient contact information and consent for one server-owned booking hold.</summary>
internal partial class BookingCheckoutModel : ObservableObject
{
  [ObservableProperty] private string name = "";
  [ObservableProperty] private string email = "";
  [ObservableProperty] private bool consent;

  internal bool CanPay => Consent && Name.Trim().Length is > 0 and <= 60 && !Name.Any(char.IsControl) &&
    Email.Trim().Length is > 0 and <= 254 && MailAddress.TryCreate(Email.Trim(), out var address) &&
    address.Address.Equals(Email.Trim(), StringComparison.OrdinalIgnoreCase);

  internal BookingCheckoutInput? Payment(int version) => CanPay
    ? new BookingCheckoutInput(Name.Trim(), version, true, "PromptPay", Email.Trim()) : null;

  internal static bool CanDisplayPaymentQr(BookingItem item, DateTimeOffset now, bool verified) =>
    verified && item.State == BookingState.Held && item.PaymentState == "Processing" && item.PaymentMethod == "PromptPay" &&
    !string.IsNullOrWhiteSpace(item.PaymentQrData) && now < item.ExpiresAt;

  internal static bool CanDisplayAdmission(BookingItem item, DateTimeOffset now, bool verified) =>
    verified && item.State == BookingState.Confirmed && item.UseUntil > now && item.RedeemedAt is null &&
    item.ArrivalState is not ("Arrived" or "CheckedIn") &&
    item.EntitlementStatus is not ("Unavailable" or "Redeemed" or "Superseded" or "Expired" or "NoUsableTickets");
}
