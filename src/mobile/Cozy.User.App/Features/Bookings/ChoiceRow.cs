namespace Cozy.User.App.Features.Bookings;

using Cozy.Mobile.Core.Bookings;

internal sealed class ChoiceRow : VerticalStackLayout
{
  private readonly Label _title = new() { FontAttributes = FontAttributes.Bold };
  private readonly Label _stock = new();
  private readonly Button _reserve = new();
  private readonly Button _retry = new() { Text = BookingText.Get("RetryHold"), IsVisible = false };
  private readonly bool _isTicket;
  private decimal _originalPrice;

  public ChoiceRow(ReservationDraft draft, bool isTicket, Func<ChoiceRow, bool, Task> reserve)
  {
    Draft = draft;
    _isTicket = isTicket;
    Spacing = 6;
    Add(_title);
    if (isTicket)
    {
      var stepper = new Stepper { Minimum = 1, Maximum = 100, Value = draft.Quantity, Increment = 1 };
      SemanticProperties.SetDescription(stepper, BookingText.Get("Quantity"));
      stepper.ValueChanged += (_, e) =>
      {
        HasUserInput = true;
        Draft.Quantity = (int)e.NewValue;
        UpdateStatus();
      };
      Add(stepper);
    }
    Add(_stock);
    _reserve.SetDynamicResource(Button.BackgroundColorProperty, "CozyAccent");
    _reserve.SetDynamicResource(Button.TextColorProperty, "CozyOnAccent");
    Add(_reserve);
    Add(_retry);
    _reserve.Clicked += async (_, _) => await reserve(this, false);
    _retry.Clicked += async (_, _) => await reserve(this, true);
  }

  public ReservationDraft Draft { get; }
  public bool HasUserInput { get; set; }
  public string Title => _title.Text ?? "";
  public string Terms { get; private set; } = "";
  public decimal Price { get; private set; }

  public void Update(string title, string terms, decimal originalPrice, decimal price, int available)
  {
    _title.Text = title;
    Terms = terms;
    _originalPrice = originalPrice;
    Price = price;
    Draft.Available = available;
    UpdateStatus();
  }

  public void SetUnavailable()
  {
    Draft.Available = 0;
    UpdateStatus();
  }

  public void UpdateStatus()
  {
    var qty = Draft.Quantity;
    _stock.Text = _isTicket
      ? BookingText.Get(Draft.Available == 0 ? "TicketsUnavailable" : qty > Draft.Available ? "InsufficientTickets" : "AvailableTickets", qty, Draft.Available)
      : BookingText.Get(Draft.Available == 0 ? "TableUnavailable" : "TableAvailable");
    var total = _originalPrice == Price ? BookingText.Get("Price", qty * Price)
      : BookingText.Get("DiscountPrice", qty * _originalPrice, qty * Price);
    _reserve.Text = Draft.CanReserve ? BookingText.Get("ReserveTotal", total)
      : BookingText.Get(!_isTicket ? "TableUnavailable" : Draft.Available == 0 ? "SoldOut" : "ReduceQuantity");
    _reserve.IsEnabled = Draft.CanReserve && !Draft.HasPendingAttempt;
    _reserve.Opacity = _reserve.IsEnabled ? 1 : 0.45;
    _retry.IsVisible = Draft.HasPendingAttempt;
  }
}
