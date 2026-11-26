namespace Cozy.Api.UnitTests.Features.Promotions;

using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cozy.Api.Features.Bookings;
using Cozy.Application.Features.Promotions;
using Cozy.Infrastructure.Features.Promotions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Xunit;

public sealed class StripeBookingPaymentTests
{
  private const string Secret = "whsec_booking_fixture";
  private sealed class CheckoutEndpoint : HttpMessageHandler
  {
    public string? Key { get; private set; }
    public string? Form { get; private set; }
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
      Assert.Equal("https://api.stripe.com/v1/checkout/sessions", request.RequestUri!.AbsoluteUri);
      Key = Assert.Single(request.Headers.GetValues("Idempotency-Key"));
      Form = Uri.UnescapeDataString(await request.Content!.ReadAsStringAsync(ct));
      return new(HttpStatusCode.OK)
      {
        Content = new StringContent("""{"id":"cs_test_123","object":"checkout.session","url":"https://checkout.stripe.com/c/pay/cs_test_123"}""",
        Encoding.UTF8, "application/json")
      };
    }
  }

  internal static StripeBookingPaymentProvider Adapter(HttpClient client) => new(new ConfigurationBuilder()
    .AddInMemoryCollection(new Dictionary<string, string?>
    {
      ["BookingPayments:Stripe:SecretKey"] = "sk_test_fixture",
      ["BookingPayments:Stripe:WebhookSecret"] = Secret,
      ["BookingPayments:Stripe:PublicBaseUrl"] = "https://cozy.example"
    }).Build(), TimeProvider.System, client);

  internal static string Sign(byte[] raw, long time)
  {
    var signed = Encoding.UTF8.GetBytes($"{time}.{Encoding.UTF8.GetString(raw)}");
    return $"t={time},v1={Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), signed)).ToLowerInvariant()}";
  }

  internal static byte[] SessionEvent(Guid booking, string venue, string status, string eventId, long amount)
    => JsonSerializer.SerializeToUtf8Bytes(new
    {
      id = eventId,
      type = "checkout.session.completed",
      livemode = false,
      data = new
      {
        @object = new
        {
          id = "cs_test",
          @object = "checkout.session",
          mode = "payment",
          client_reference_id = booking.ToString("N"),
          metadata = new { cozy_booking = "1", venue_id = venue },
          payment_status = status,
          payment_intent = "pi_test",
          amount_total = amount,
          currency = "thb"
        }
      }
    });

  private sealed class PromptPayEndpoint : HttpMessageHandler
  {
    public string? Form { get; private set; }
    public string? Key { get; private set; }
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
      Assert.Equal("/v1/payment_intents", request.RequestUri!.AbsolutePath);
      Key = Assert.Single(request.Headers.GetValues("Idempotency-Key"));
      Form = Uri.UnescapeDataString(await request.Content!.ReadAsStringAsync(ct));
      return new(HttpStatusCode.OK) { Content = new StringContent("""{"id":"pi_qr","object":"payment_intent","status":"requires_action","next_action":{"type":"promptpay_display_qr_code","promptpay_display_qr_code":{"data":"000201testqr"}}}""", Encoding.UTF8, "application/json") };
    }
  }

  [Fact]
  public async Task Promptpay_uses_server_amount_email_and_stable_key_without_client_secret()
  {
    var handler = new PromptPayEndpoint();
    using var http = new HttpClient(handler);
    var id = Guid.NewGuid();
    var result = await Adapter(http).StartAsync(new(id, "venue", 123.45m, "THB", "PromptPay", "guest@example.com"), TestContext.Current.CancellationToken);
    Assert.Equal("000201testqr", result.QrData);
    Assert.Equal("pi_qr", result.IntentId);
    Assert.Null(result.Url);
    Assert.Equal("promptpay-" + id.ToString("N"), handler.Key);
    Assert.Contains("amount=12345", handler.Form);
    Assert.Contains("confirm=true", handler.Form);
    Assert.Contains("payment_method_data[billing_details][email]=guest@example.com", handler.Form);
    Assert.Contains("metadata[booking_id]=" + id.ToString("N"), handler.Form);
  }

  [Fact]
  public async Task Promptpay_success_event_is_verified_without_hosted_checkout()
  {
    var booking = Guid.NewGuid();
    var payload = JsonSerializer.SerializeToUtf8Bytes(new
    {
      id = "evt_promptpay", type = "payment_intent.succeeded", livemode = false,
      data = new { @object = new { id = "pi_promptpay", @object = "payment_intent", status = "succeeded",
        amount_received = 175025, amount = 175025, currency = "thb",
        metadata = new { cozy_booking = "1", venue_id = "venue-1", booking_id = booking.ToString("N") } } }
    });
    using var client = new HttpClient();
    var result = await Adapter(client).VerifyAsync(payload, Sign(payload, DateTimeOffset.UtcNow.ToUnixTimeSeconds()), TestContext.Current.CancellationToken);
    Assert.NotNull(result);
    Assert.Equal(booking, result.Reference);
    Assert.Equal(1750.25m, result.Amount);
    Assert.True(result.Paid);
  }

  [Fact]
  public async Task Checkout_session_uses_booking_id_minor_units_and_configured_return_url()
  {
    var endpoint = new CheckoutEndpoint();
    using var client = new HttpClient(endpoint);
    var booking = Guid.NewGuid();
    var provider = Adapter(client);
    var result = await provider.StartAsync(new(booking, "venue-1", 1750.25m, "THB"), TestContext.Current.CancellationToken);
    Assert.Equal("https://checkout.stripe.com/c/pay/cs_test_123", result.Url);
    Assert.Null(result.Result);
    Assert.Equal(booking.ToString("N"), endpoint.Key);
    Assert.Contains("[unit_amount]=175025", endpoint.Form);
    Assert.Contains("metadata[venue_id]=venue-1", endpoint.Form);
    Assert.Contains($"success_url=https://cozy.example/api/v1/payments/bookings/return/{booking:D}", endpoint.Form);
  }

  [Fact]
  public async Task Customer_host_serves_the_return_link_and_authenticates_Stripe_callbacks()
  {
    using var host = new WebApplicationFactory<BookingsController>().WithWebHostBuilder(builder =>
    {
      builder.UseEnvironment("Production");
      builder.UseSetting("BookingPayments:Provider", "Stripe");
      builder.UseSetting("BookingPayments:Stripe:SecretKey", "sk_test_fixture");
      builder.UseSetting("BookingPayments:Stripe:WebhookSecret", Secret);
      builder.UseSetting("BookingPayments:Stripe:PublicBaseUrl", "https://cozy.example");
    });
    using var client = host.CreateClient();
    var ct = TestContext.Current.CancellationToken;
    var booking = Guid.NewGuid();
    var landing = await client.GetStringAsync($"/api/v1/payments/bookings/return/{booking:D}", ct);
    Assert.Contains($"cozy://booking/{booking:D}", landing);
    client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("th-TH");
    var thai = await client.GetStringAsync($"/api/v1/payments/bookings/return/{booking:D}", ct);
    Assert.Contains("กลับไปที่ Cozy", thai);
    var raw = Encoding.UTF8.GetBytes("""{"type":"customer.created","livemode":false}""");
    async Task<HttpStatusCode> Send(string? header, byte[] payload)
    {
      using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/payments/bookings/callback") { Content = new ByteArrayContent(payload) };
      if (header != null) request.Headers.Add(header, Sign(raw, DateTimeOffset.UtcNow.ToUnixTimeSeconds()));
      using var response = await client.SendAsync(request, ct);
      return response.StatusCode;
    }
    Assert.Equal(HttpStatusCode.Unauthorized, await Send(null, raw));
    Assert.Equal(HttpStatusCode.Unauthorized, await Send("X-Payment-Signature", raw));
    Assert.Equal(HttpStatusCode.RequestEntityTooLarge, await Send("Stripe-Signature", new byte[65537]));
    Assert.Equal(HttpStatusCode.OK, await Send("Stripe-Signature", raw));
  }

  [Fact]
  public async Task Only_a_recent_signed_paid_event_can_settle_the_linked_session()
  {
    using var client = new HttpClient(new CheckoutEndpoint());
    var provider = Adapter(client);
    var booking = Guid.NewGuid();
    var ct = TestContext.Current.CancellationToken;
    byte[] Payload(string status) => SessionEvent(booking, "venue-1", status, "evt_test", 175025);
    var bytes = Payload("paid");
    var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    var expected = new VerifiedPayment("evt_test", "pi_test", booking, "venue-1", 1750.25m, "THB", true);
    Assert.Equal(expected, await provider.VerifyAsync(bytes, Sign(bytes, now), ct));
    Assert.Null(await provider.VerifyAsync(Payload("unpaid"), Sign(Payload("unpaid"), now), ct));
    await Assert.ThrowsAsync<CommerceException>(() => provider.VerifyAsync(Payload("unpaid"), Sign(bytes, now), ct));
    await Assert.ThrowsAsync<CommerceException>(() => provider.VerifyAsync(bytes, Sign(bytes, now - 400), ct));
    await Assert.ThrowsAsync<CommerceException>(() => provider.VerifyAsync(bytes, "malformed", ct));
  }
}
