namespace Cozy.Mobile.Tests;

using Cozy.Contracts.Features.Promotions;
using Cozy.User.App.Features.Bookings;
using Xunit;

public sealed class BookingCheckoutModelTests
{
  [Fact]
  public void Refreshed_unusable_entitlements_cannot_display_admission_codes()
  {
    var now = DateTimeOffset.UtcNow;
    var item = new BookingItem(Guid.NewGuid(), Guid.NewGuid(), null, "Admission", null, BookingState.Confirmed,
      500, 500, now.AddMinutes(1), now, now.AddHours(4), "", "", null, null, "ref", null,
      EntitlementStatus: "Available");
    Assert.True(BookingCheckoutModel.CanDisplayAdmission(item, now, true));
    Assert.False(BookingCheckoutModel.CanDisplayAdmission(item, now, false));
    foreach (var status in new[] { "NoUsableTickets", "Redeemed", "Superseded", "Expired", "Unavailable" })
    {
      Assert.False(BookingCheckoutModel.CanDisplayAdmission(item with { EntitlementStatus = status }, now, true));
    }
    Assert.False(BookingCheckoutModel.CanDisplayAdmission(item, item.UseUntil, true));
    Assert.False(BookingCheckoutModel.CanDisplayAdmission(item with { ArrivalState = "Arrived" }, now, true));
  }

  [Theory]
  [InlineData("", "a@example.com", true)]
  [InlineData("Guest", "Guest <a@example.com>", true)]
  [InlineData("Guest", "bad email", true)]
  [InlineData("Guest", "a@example.com", false)]
  public void Invalid_booking_contact_or_consent_cannot_start_checkout(string name, string email, bool consent)
  {
    var form = new BookingCheckoutModel { Name = name, Email = email, Consent = consent };
    Assert.Null(form.Payment(7));
  }

  [Fact]
  public void Payment_preserves_accepted_version_and_uses_trimmed_promptpay_contact()
  {
    var form = new BookingCheckoutModel { Name = "   Guest   ", Email = "  a@example.com  ", Consent = true };
    Assert.Equal(new BookingCheckoutInput("Guest", 7, true, "PromptPay", "a@example.com"), form.Payment(7));
  }

  [Fact]
  public void Only_verified_unexpired_processing_holds_can_display_a_payment_qr()
  {
    var now = DateTimeOffset.UtcNow;
    var hold = new BookingItem(Guid.NewGuid(), Guid.NewGuid(), null, "Booth", "A1", BookingState.Held,
      500, 500, now.AddMinutes(1), now, now.AddHours(4), "", "", null, null, "ref", null,
      PaymentState: "Processing", PaymentMethod: "PromptPay", PaymentQrData: "payload");
    Assert.True(BookingCheckoutModel.CanDisplayPaymentQr(hold, now, true));
    Assert.False(BookingCheckoutModel.CanDisplayPaymentQr(hold, now, false));
    Assert.False(BookingCheckoutModel.CanDisplayPaymentQr(hold, hold.ExpiresAt, true));
    Assert.False(BookingCheckoutModel.CanDisplayPaymentQr(hold with { State = BookingState.Confirmed }, now, true));
    Assert.False(BookingCheckoutModel.CanDisplayPaymentQr(hold with { PaymentMethod = "Hosted" }, now, true));
  }
}
