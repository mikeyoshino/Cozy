namespace Cozy.Infrastructure.Features.Promotions;

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cozy.Application.Features.Promotions;

public sealed record PaymentOrder(Guid Reference, string Recipient, decimal Amount, string Currency, string Method = "Hosted", string? Email = null);
public sealed record VerifiedPayment(string EventId, string TransactionId, Guid Reference, string Recipient,
  decimal Amount, string Currency, bool Paid);
public sealed record ProviderCheckout(string? Url, VerifiedPayment? Result, string? QrData = null, string? IntentId = null);

/// <summary>Adapters must start/recover checkout idempotently by Reference and authenticate callbacks before returning them.</summary>
public interface IBookingPaymentProvider
{
  string SignatureHeader => "X-Payment-Signature";
  void EnsureCheckoutConfigured() { }
  Task<ProviderCheckout> StartAsync(PaymentOrder order, CancellationToken ct);
  Task<VerifiedPayment?> VerifyAsync(byte[] payload, string? signature, CancellationToken ct);
}

public sealed class UnconfiguredBookingPaymentProvider : IBookingPaymentProvider
{
  public void EnsureCheckoutConfigured() => throw new CommerceException("Payments are unavailable at this venue.", 503);
  public Task<ProviderCheckout> StartAsync(PaymentOrder order, CancellationToken ct)
    => throw new CommerceException("Payments are unavailable at this venue.", 503);

  public Task<VerifiedPayment?> VerifyAsync(byte[] payload, string? signature, CancellationToken ct)
    => throw new CommerceException("Payment provider is not configured.", 503);
}

/// <summary>Register only in the Development host. Its simulated charge is derived entirely from the stored order.</summary>
public sealed class DevelopmentBookingPaymentProvider(IConfiguration configuration) : IBookingPaymentProvider
{
  public Task<ProviderCheckout> StartAsync(PaymentOrder order, CancellationToken ct)
    => Task.FromResult(new ProviderCheckout(null, new VerifiedPayment($"dev-capture-{order.Reference:N}",
      $"dev-{order.Reference:N}", order.Reference, order.Recipient, order.Amount, order.Currency, true)));

  public Task<VerifiedPayment?> VerifyAsync(byte[] payload, string? signature, CancellationToken ct)
  {
    var secret = configuration["BookingPayments:DevelopmentWebhookSecret"];

    if (string.IsNullOrEmpty(secret) || secret.Length < 32 || string.IsNullOrEmpty(signature))
    {
      throw new CommerceException("Unverified payment callback.", 401);
    }

    var mac = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), payload);
    byte[] supplied;
    try { supplied = Convert.FromHexString(signature); }
    catch (FormatException) { throw new CommerceException("Unverified payment callback.", 401); }

    if (!CryptographicOperations.FixedTimeEquals(mac, supplied))
    {
      throw new CommerceException("Unverified payment callback.", 401);
    }

    try
    {
      return Task.FromResult<VerifiedPayment?>(JsonSerializer.Deserialize<VerifiedPayment>(payload, JsonSerializerOptions.Web)
        ?? throw new CommerceException("Missing provider event.", 400));
    }
    catch (JsonException) { throw new CommerceException("Malformed provider event.", 400); }
  }
}
