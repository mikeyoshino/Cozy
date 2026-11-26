namespace Cozy.Club.Web.Components.Pages.Bookings;

using Cozy.Club.Web.Components.UI.Forms;
using Cozy.Contracts.Features.Bookings;

public partial class PaymentCasesPanel
{
  private string? Filter = "open", Disposition = "RefundVerified", Evidence, Note, Cursor;
  private readonly Stack<string?> History = [];
  private PaymentCasePage Page = new([], null);
  private PaymentCase? Selected;
  private ResolvePaymentCase? Pending;

  private CozySelectOption[] Filters => [new("open", L["BkOpen"]), new("resolved", L["BkResolved"]), new("all", L["BkAll"])];
  private CozySelectOption[] Dispositions => [new("RefundVerified", L["BkRefundVerified"]), new("SettledExternally", L["BkSettledExternally"])];

  protected override async Task LoadAsync()
  {
    await Read(null);
    History.Clear();
    Selected = null;
  }

  private Task ChangeFilter(string? value) => RunAsync(async () =>
  {
    Filter = value;
    await LoadAsync();
  });

  private async Task Read(string? cursor)
  {
    var path = "payment-exceptions?status=" + Filter + (cursor == null ? "" : "&cursor=" + Uri.EscapeDataString(cursor));
    Page = await Api.GetAsync<PaymentCasePage>(Venue.Path(path));
    Cursor = cursor;
  }

  private Task Next() => RunAsync(async () =>
  {
    var old = Cursor;
    await Read(Page.NextCursor);
    History.Push(old);
    Selected = null;
  });

  private Task Previous() => RunAsync(async () =>
  {
    await Read(History.Peek());
    History.Pop();
    Selected = null;
  });

  private Task Open(string id) => RunAsync(async () =>
  {
    Selected = await Api.GetAsync<PaymentCase>(Venue.Path($"payment-exceptions/{id}"));
    Pending = null;
    Evidence = Note = "";
  });

  private Task Resolve() => RunAsync(async () =>
  {
    var item = Selected!;
    var input = new ResolvePaymentCase(item.Version, Pending?.RequestKey ?? Guid.NewGuid(), Disposition!, Evidence?.Trim() ?? "", Note?.Trim() ?? "");
    if (Pending != null && Pending != input)
    {
      input = input with { RequestKey = Guid.NewGuid() };
    }
    Pending = input;
    Selected = await Api.SendAsync<PaymentCase>(HttpMethod.Post, Venue.Path($"payment-exceptions/{item.Id}/resolutions"), input);
    await Read(Cursor);
  }, L["BkSaved"]);
}
