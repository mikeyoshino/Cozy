namespace Cozy.Club.Web.Components.Pages.FlashDeals;

using Cozy.Contracts.Club;
using Cozy.Contracts.Features.Promotions;

public partial class FlashDealManager
{
  [Microsoft.AspNetCore.Components.SupplyParameterFromQuery(Name = "template")] private Guid? RequestedTemplate { get; set; }
  [Microsoft.AspNetCore.Components.SupplyParameterFromQuery(Name = "format")] private string? RequestedFormat { get; set; }
  private IDictionary<string, string[]> FieldErrors = new Dictionary<string, string[]>();
  private PromotionItem[] Templates = [];
  private DealItem[] Deals = [];
  private PromotionItem? Current;
  private int? Quota;
  private DateTime EndTime;
  private bool IsFlash;
  private string OfferFormat
  {
    get => IsFlash ? "flash" : "regular";
    set => IsFlash = value == "flash";
  }
  private bool Checking;
  private DealItem? Preview;
  private string? PreviewError;
  private int _previewRevision;
  private ActivateOffer? _request;
  private readonly Dictionary<(Guid, int, string), Guid> _operationKeys = [];
  private bool CanFlash => Venue.Has(ClubPermission.FlashDealsActivate);
  private bool CanStandard => Venue.Has(ClubPermission.PromotionsManage);
  private bool CanActivate(DealItem d) => d.IsFlash ? CanFlash : CanStandard;
  private bool CanStop(DealItem d) => d.IsFlash ? Venue.Has(ClubPermission.FlashDealsStop) : CanStandard;

  protected override async Task LoadAsync()
  {
    Deals = await Api.GetAsync<DealItem[]>(Venue.Path("flash-deals"));
    if (CanStandard || CanFlash)
    {
      Templates = await Api.GetAsync<PromotionItem[]>(Venue.Path("promotions"));
      if (Current is null)
      {
        IsFlash = CanFlash && (!CanStandard || RequestedFormat != "regular");
      }

      var desired = Current?.Id ?? RequestedTemplate;
      SetTemplate(Templates.FirstOrDefault(t => t.Id == desired) ?? Templates.FirstOrDefault());
      await PreviewAsync();
    }
  }

  private string Time(DateTimeOffset time) => Venue.Local(time).ToString("dd/MM/yyyy HH:mm");
  private static string Count(int? count) => count?.ToString() ?? "ไม่จำกัด";
  private static string Benefit(PromotionInput p) => p.Kind switch
  {
    OfferKind.Amount => $"ลด ฿{p.Value:N2}",
    OfferKind.Percent => $"ลด {p.Value:0.##}%",
    _ => "รับสิทธิ์หน้าร้าน"
  };
  private static string Scope(PromotionInput p) => p.TableCode is { } code ? $"โต๊ะ {code}"
    : p.Zone is { } zone ? $"โซน {zone}" : p.TicketTypeId.HasValue ? "เฉพาะประเภทตั๋วที่กำหนด"
    : p.GigId.HasValue ? "เฉพาะงานที่กำหนด" : "โต๊ะที่เปิดขาย";
  private static string StateLabel(DealState state) => state switch
  {
    DealState.Active => "กำลังใช้งาน",
    DealState.Paused => "หยุดชั่วคราว",
    DealState.SoldOut => "สิทธิ์หมด",
    DealState.Ended => "สิ้นสุด",
    _ => "พร้อมเปิด"
  };

  private void SetTemplate(PromotionItem? template)
  {
    Current = template;
    Quota = template?.Details.Quota;
    if (template is not null)
    {
      EndTime = Venue.Local(template.Details.ClaimUntil);
    }
  }

  private async Task SelectAsync(Microsoft.AspNetCore.Components.ChangeEventArgs e)
  {
    SetTemplate(Templates.FirstOrDefault(t => t.Id.ToString() == e.Value?.ToString()));
    await PreviewAsync();
  }

  private async Task PreviewAsync()
  {
    int revision = ++_previewRevision;
    Checking = true;
    Preview = null;
    PreviewError = null;
    FieldErrors.Clear();
    try
    {
      if (Current is null)
      {
        return;
      }

      if (Quota is <= 0)
      {
        throw new ArgumentException("จำนวนสิทธิ์ต้องมากกว่าศูนย์");
      }

      var requested = new ActivateOffer(Current.Id, Current.Details.Version, Quota, Venue.Instant(EndTime),
        _request?.RequestKey ?? Guid.NewGuid(), IsFlash);
      if (_request != requested)
      {
        requested = requested with { RequestKey = Guid.NewGuid() };
      }

      _request = requested;
      var result = await Api.SendAsync<DealItem>(HttpMethod.Post, Venue.Path("flash-deals/preview"), requested);
      if (revision == _previewRevision)
      {
        Preview = result;
      }
    }
    catch (Exception ex) when (ex is ClubApiException or ArgumentException)
    {
      if (revision == _previewRevision)
      {
        PreviewError = ex.Message;
        if (ex is ClubApiException failure)
        {
          FieldErrors = failure.FieldErrors;
        }
      }
    }
    finally
    {
      if (revision == _previewRevision)
      {
        Checking = false;
      }
    }
  }

  private static string FieldLabel(string key) => key switch
  {
    "inventory" => "จำนวนโต๊ะหรือตั๋วที่ตรงเงื่อนไข",
    "claimFrom" => "เวลารับสิทธิ์",
    "promotionId" => "โปรโมชั่น",
    "venueId" => "สาขา",
    "sponsor" => "ผู้ออกค่าใช้จ่าย",
    _ => key
  };

  private Task ActivateAsync() => RunAsync(async () =>
  {
    if (Checking || Preview is null || _request is null)
    {
      return;
    }

    await Api.SendAsync<DealItem>(HttpMethod.Post, Venue.Path("flash-deals/activate"), _request);
    Preview = null;
    await LoadAsync();
  }, "เปิดข้อเสนอแล้ว");

  private Task TransitionAsync(DealItem deal, string action) => RunAsync(async () =>
  {
    var operation = (deal.Id, deal.Version, action);
    if (!_operationKeys.TryGetValue(operation, out var key))
    {
      _operationKeys[operation] = key = Guid.NewGuid();
    }

    await Api.SendAsync<DealItem>(HttpMethod.Post, Venue.Path($"flash-deals/{deal.Id}/{action}"),
      new ChangeDeal(deal.Version, key));
    await LoadAsync();
  }, "อัปเดตสถานะข้อเสนอแล้ว");
}
