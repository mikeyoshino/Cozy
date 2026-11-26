namespace Cozy.Infrastructure.Features.Promotions;

using System.Text;
using Cozy.Application.Features.Promotions;
using Cozy.Contracts.Club;
using Cozy.Contracts.Features.Bookings;
using Cozy.Domain.Features.Promotions;

public sealed partial class CommerceService
{
  private sealed record CaseRecord
  {
    public required ProviderReceipt Receipt { get; init; }
    public required PromotionReservation Booking { get; init; }
    public PaymentCaseResolution? Resolution { get; init; }
  }

  private IQueryable<CaseRecord> CaseRecords(Guid venue)
  {
    return from receipt in providerReceiptRepository.Query().AsNoTracking()
           join booking in promotionReservationRepository.Query() on receipt.ReservationId equals booking.Id
           join resolution in unitOfWork.Repository<PaymentCaseResolution>().Query()
             on receipt.Id equals resolution.ReceiptId into matches
           from resolution in matches.DefaultIfEmpty()
           where receipt.NeedsReconciliation && booking.VenueId == venue
           select new CaseRecord { Receipt = receipt, Booking = booking, Resolution = resolution };
  }

  private static string EncodeCase(string value)
  {
    return Convert.ToBase64String(Encoding.UTF8.GetBytes(value)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
  }

  private static string DecodeCase(string value)
  {
    try
    {
      if (value.Length is 0 or > 1500)
      {
        throw new FormatException();
      }
      var encoded = value.Replace('-', '+').Replace('_', '/');
      return Encoding.UTF8.GetString(Convert.FromBase64String(encoded.PadRight((encoded.Length + 3) / 4 * 4, '=')));
    }
    catch (FormatException)
    {
      throw new CommerceException("Invalid payment case reference.", 422, "caseId");
    }
  }

  private static PaymentCase StaffCase(CaseRecord record)
  {
    var r = record.Receipt;
    var b = record.Booking;
    var resolution = record.Resolution;
    var reason = r.Amount != b.Price ? "AmountMismatch" : r.Currency != "THB" ? "CurrencyMismatch" :
      !string.Equals(r.Recipient, b.VenueId.ToString("N"), StringComparison.OrdinalIgnoreCase) ? "RecipientMismatch" :
      b.Status == ReservationStatus.Reconciliation ? "LatePayment" : "ConflictingCapture";
    return new(EncodeCase(r.Id), b.Id, r.ReceivedAt, b.Price, r.Amount, r.Currency, reason, resolution == null ? 0 : 1,
      resolution?.Disposition, resolution?.EvidenceRef, resolution?.Note);
  }

  public async Task<PaymentCasePage> PaymentCases(Guid venue, string status, string? cursor, int limit, CancellationToken ct)
  {
    await Require(venue, ct, ClubPermission.PaymentsReconcile);
    Check(status is "open" or "resolved" or "all" && limit is >= 1 and <= 100, "status", "Invalid payment case filter or page size.");
    var query = CaseRecords(venue);
    if (status != "all")
    {
      query = query.Where(x => (x.Resolution != null) == (status == "resolved"));
    }
    if (cursor != null)
    {
      var from = DecodeCase(cursor);
      query = query.Where(x => string.Compare(x.Receipt.Id, from) > 0);
    }
    var rows = await query.OrderBy(x => x.Receipt.Id).Take(limit + 1).ToArrayAsync(ct);
    return new(rows.Take(limit).Select(StaffCase).ToArray(), rows.Length > limit ? EncodeCase(rows[limit - 1].Receipt.Id) : null);
  }

  public async Task<PaymentCase> PaymentCaseDetail(Guid venue, string encoded, CancellationToken ct)
  {
    await Require(venue, ct, ClubPermission.PaymentsReconcile);
    var id = DecodeCase(encoded);
    return StaffCase(Found(await CaseRecords(venue).SingleOrDefaultAsync(x => x.Receipt.Id == id, ct)));
  }

  public Task<PaymentCase> ResolveCase(Guid venue, string encoded, ResolvePaymentCase input, CancellationToken ct)
  {
    return Write(venue, async () =>
    {
      await Require(venue, ct, ClubPermission.PaymentsReconcile);
      var id = DecodeCase(encoded);
      var record = Found(await CaseRecords(venue).SingleOrDefaultAsync(x => x.Receipt.Id == id, ct));
      var evidence = input.EvidenceRef?.Trim() ?? "";
      var note = input.Note?.Trim() ?? "";
      Check(input.RequestKey != Guid.Empty && input.Disposition is "RefundVerified" or "SettledExternally"
        && evidence.Length is > 0 and <= 160 && note.Length <= 500 && !evidence.Any(char.IsControl),
        "evidenceRef", "Provide a supported disposition and an external evidence reference.");
      if (record.Resolution is { } existing)
      {
        Check(existing.ActorId == current.UserId && existing.RequestKey == input.RequestKey &&
          existing.Disposition == input.Disposition && existing.EvidenceRef == evidence && existing.Note == note,
          "version", "The payment case has already been resolved.", 409);
        return StaffCase(record);
      }
      MatchVersion(0, input.Version);
      var resolution = new PaymentCaseResolution
      {
        ReceiptId = id,
        VenueId = venue,
        ActorId = current.UserId,
        RequestKey = input.RequestKey,
        ResolvedAt = Now,
        Disposition = input.Disposition,
        EvidenceRef = evidence,
        Note = note
      };
      unitOfWork.Repository<PaymentCaseResolution>().Add(resolution);
      Audit(venue, "payment.case.resolved", record.Booking.Id, null, new { input.Disposition, input.RequestKey });
      return StaffCase(record with { Resolution = resolution });
    }, ct);
  }
}
