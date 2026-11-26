namespace Cozy.Infrastructure.Features.Promotions;

using System.Text;
using System.Text.Json;
using Cozy.Application.Features.Promotions;
using Stripe;
using Stripe.Checkout;

/// <summary>Hosted Checkout on the configured Stripe account. The signed venue tag identifies its booking ledger.</summary>
public sealed class StripeBookingPaymentProvider(IConfiguration config, TimeProvider clock, HttpClient http) : IBookingPaymentProvider
{
  private const string Section = "BookingPayments:Stripe:";
  private static readonly UTF8Encoding Utf8 = new(false, true);

  private string ApiKey()
  {
    var key = config[Section + "SecretKey"];
    return key != null && (key.StartsWith("sk_live_", StringComparison.Ordinal) || key.StartsWith("rk_live_", StringComparison.Ordinal) ||
      key.StartsWith("sk_test_", StringComparison.Ordinal) || key.StartsWith("rk_test_", StringComparison.Ordinal)) ? key : throw Unconfigured();
  }

  private string SigningSecret() => config[Section + "WebhookSecret"] is string value && value.StartsWith("whsec_", StringComparison.Ordinal)
    ? value : throw Unconfigured();
  private static CommerceException Unconfigured() => new("Stripe booking payments are not configured.", 503);

  public string SignatureHeader => "Stripe-Signature";

  private Uri PublicOrigin()
  {
    if (!Uri.TryCreate(config[Section + "PublicBaseUrl"], UriKind.Absolute, out var origin) || origin.Scheme != "https" ||
      origin.UserInfo.Length != 0 || origin.Query.Length != 0 || origin.Fragment.Length != 0)
    {
      throw Unconfigured();
    }

    return origin;
  }

  public void EnsureCheckoutConfigured()
  {
    _ = ApiKey();
    _ = SigningSecret();
    _ = PublicOrigin();
  }

  public async Task<ProviderCheckout> StartAsync(PaymentOrder order, CancellationToken ct)
  {
    if (order.Method == "PromptPay")
    {
      return await StartPromptPayAsync(order, ct);
    }
    var key = ApiKey();
    _ = SigningSecret();
    var origin = PublicOrigin();
    if (order.Amount <= 0 || order.Currency != "THB" || decimal.Round(order.Amount, 2) != order.Amount)
    {
      throw new CommerceException("Invalid Stripe booking amount or currency.", 422);
    }

    var reference = order.Reference.ToString("N");
    var returnUrl = new Uri(origin, $"/api/v1/payments/bookings/return/{order.Reference:D}").AbsoluteUri;
    var options = new SessionCreateOptions
    {
      Mode = "payment",
      SuccessUrl = returnUrl,
      CancelUrl = returnUrl,
      ClientReferenceId = reference,
      AdaptivePricing = new() { Enabled = false },
      Metadata = new() { ["cozy_booking"] = "1", ["venue_id"] = order.Recipient },
      LineItems = [new() { Quantity = 1, PriceData = new() { Currency = "thb",
        UnitAmount = decimal.ToInt64(order.Amount * 100), ProductData = new() { Name = "Cozy venue booking" } } }]
    };
    try
    {
      var client = new StripeClient(key, httpClient: new SystemNetHttpClient(http, maxNetworkRetries: 0, enableTelemetry: false));
      var session = await client.V1.Checkout.Sessions.CreateAsync(options, new RequestOptions { IdempotencyKey = reference }, ct);
      if (!Uri.TryCreate(session.Url, UriKind.Absolute, out var url) || url.Scheme != "https")
      {
        throw new CommerceException("Stripe returned an invalid checkout session.", 502);
      }

      return new(session.Url, null);
    }
    catch (Exception ex) when (ex is StripeException or HttpRequestException || ex is OperationCanceledException && !ct.IsCancellationRequested)
    {
      throw new CommerceException("Stripe checkout is unavailable. Retry this booking.", 503);
    }
  }

  private async Task<ProviderCheckout> StartPromptPayAsync(PaymentOrder order, CancellationToken ct)
  {
    if (order.Amount <= 0 || order.Currency != "THB" || decimal.Round(order.Amount, 2) != order.Amount ||
      !System.Net.Mail.MailAddress.TryCreate(order.Email, out var email) || email.Address != order.Email)
    {
      throw new CommerceException("Enter a valid payment email and THB amount.", 422);
    }
    _ = SigningSecret();
    var client = new StripeClient(ApiKey(), httpClient: new SystemNetHttpClient(http, maxNetworkRetries: 0, enableTelemetry: false));
    try
    {
      var intent = await client.V1.PaymentIntents.CreateAsync(new PaymentIntentCreateOptions
      {
        Amount = decimal.ToInt64(order.Amount * 100), Currency = "thb", Confirm = true,
        AllowedPaymentMethodTypes = ["promptpay"],
        PaymentMethodData = new() { Type = "promptpay", BillingDetails = new() { Email = order.Email } },
        Metadata = new() { ["cozy_booking"] = "1", ["venue_id"] = order.Recipient, ["booking_id"] = order.Reference.ToString("N") },
      }, new RequestOptions { IdempotencyKey = "promptpay-" + order.Reference.ToString("N") }, ct);
      if (intent.Status != "requires_action" || intent.NextAction?.PromptpayDisplayQrCode?.Data is not { Length: > 0 and <= 4096 } data)
      {
        throw new CommerceException("Stripe returned no PromptPay QR code. Check payment status before retrying.", 502);
      }
      return new(null, null, data, intent.Id);
    }
    catch (Exception ex) when (ex is StripeException or HttpRequestException || ex is OperationCanceledException && !ct.IsCancellationRequested)
    {
      throw new CommerceException("Stripe PromptPay is unavailable. Retry this booking.", 503);
    }
  }

  public Task<VerifiedPayment?> VerifyAsync(byte[] payload, string? signature, CancellationToken ct)
  {
    ct.ThrowIfCancellationRequested();
    var key = ApiKey();
    var secret = SigningSecret();
    if (string.IsNullOrWhiteSpace(signature))
    {
      throw new CommerceException("Missing Stripe signature.", 401);
    }

    string raw;
    try
    {
      raw = Utf8.GetString(payload);
      EventUtility.ValidateSignature(raw, signature, secret, EventUtility.DefaultTimeTolerance, clock.GetUtcNow().ToUnixTimeSeconds());
    }
    catch (Exception ex) when (ex is StripeException or DecoderFallbackException or FormatException or OverflowException)
    {
      throw new CommerceException("Unverified Stripe webhook.", 401);
    }
    try
    {
      using var doc = JsonDocument.Parse(raw);
      var root = doc.RootElement;
      if (root.GetProperty("livemode").GetBoolean() != key.Contains("_live_", StringComparison.Ordinal) ||
        root.TryGetProperty("account", out var account) && account.ValueKind == JsonValueKind.String)
      {
        throw new CommerceException("Stripe event account or mode does not match this merchant.", 400);
      }

      var type = root.GetProperty("type").GetString();
      if (type is "payment_intent.succeeded" or "payment_intent.canceled")
      {
        var paymentIntent = root.GetProperty("data").GetProperty("object");
        if (!paymentIntent.TryGetProperty("metadata", out var metadata) || !metadata.TryGetProperty("cozy_booking", out var tag) || tag.GetString() != "1")
        {
          return Task.FromResult<VerifiedPayment?>(null);
        }
        if (paymentIntent.GetProperty("object").GetString() != "payment_intent" ||
            !Guid.TryParse(metadata.GetProperty("booking_id").GetString(), out var booking))
        {
          throw new CommerceException("Invalid Stripe booking reference.", 400);
        }
        var succeeded = type == "payment_intent.succeeded";
        if (paymentIntent.GetProperty("status").GetString() != (succeeded ? "succeeded" : "canceled"))
        {
          throw new CommerceException("Stripe payment event status mismatch.", 400);
        }
        return Task.FromResult<VerifiedPayment?>(new(root.GetProperty("id").GetString()!, paymentIntent.GetProperty("id").GetString()!,
          booking, metadata.GetProperty("venue_id").GetString()!, paymentIntent.GetProperty(succeeded ? "amount_received" : "amount").GetInt64() / 100m,
          paymentIntent.GetProperty("currency").GetString()?.ToUpperInvariant() ?? "", succeeded));
      }
      if (type is not ("checkout.session.completed" or "checkout.session.async_payment_succeeded" or "checkout.session.async_payment_failed" or "checkout.session.expired"))
      {
        return Task.FromResult<VerifiedPayment?>(null);
      }

      var session = root.GetProperty("data").GetProperty("object");
      if (!session.TryGetProperty("metadata", out var meta) || meta.ValueKind != JsonValueKind.Object ||
        !meta.TryGetProperty("cozy_booking", out var marker) || marker.GetString() != "1")
      {
        return Task.FromResult<VerifiedPayment?>(null);
      }

      if (session.GetProperty("object").GetString() != "checkout.session" || session.GetProperty("mode").GetString() != "payment" ||
        !Guid.TryParse(session.GetProperty("client_reference_id").GetString(), out var reference))
      {
        throw new CommerceException("Invalid Stripe booking reference.", 400);
      }

      var paid = type is "checkout.session.completed" or "checkout.session.async_payment_succeeded";
      if (paid && session.GetProperty("payment_status").GetString() != "paid")
      {
        return Task.FromResult<VerifiedPayment?>(null);
      }

      var transaction = session.TryGetProperty("payment_intent", out var intent) ? intent.GetString() : null;
      if (paid && string.IsNullOrWhiteSpace(transaction))
      {
        throw new CommerceException("Missing Stripe payment intent.", 400);
      }

      return Task.FromResult<VerifiedPayment?>(new(root.GetProperty("id").GetString()!, transaction ?? session.GetProperty("id").GetString()!,
        reference, meta.GetProperty("venue_id").GetString()!, session.GetProperty("amount_total").GetInt64() / 100m,
        session.GetProperty("currency").GetString()?.ToUpperInvariant() ?? "", paid));
    }
    catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
    {
      throw new CommerceException("Malformed Stripe booking event.", 400);
    }
  }
}
