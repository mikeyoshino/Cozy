namespace Cozy.User.App.Features.Community;

using Cozy.Contracts.Features.Parties.CreateParty;
using Cozy.Mobile.Core.Social;
using System.Security.Cryptography;

public sealed class CreatePartyPage : SocialPage
{
  private static readonly PartyCreationJournal CreationJournal = new(new PartyCreationStorage());
  private readonly Entry _name = new() { Placeholder = SocialText.Get("social.party_name"), MaxLength = 100 };
  private readonly Entry _place = new() { Placeholder = SocialText.Get("social.party_place"), MaxLength = 300 };
  private readonly Entry _capacity = new() { Placeholder = SocialText.Get("social.people"), Text = "4", Keyboard = Keyboard.Numeric };
  private readonly Entry _minimum = new() { Text = "20", Keyboard = Keyboard.Numeric };
  private readonly Entry _maximum = new() { Placeholder = SocialText.Get("social.optional"), Keyboard = Keyboard.Numeric };
  private readonly DatePicker _date = new() { Date = DateTime.Today.AddDays(1), MinimumDate = DateTime.Today };
  private readonly TimePicker _time = new() { Time = new TimeSpan(20, 0, 0) };

  public CreatePartyPage()
  {
    Title = SocialText.Get("social.create_party");
    foreach (var entry in new[] { _name, _place, _capacity, _minimum, _maximum })
    {
      entry.TextColor = SocialUi.Ink; entry.PlaceholderColor = SocialUi.Muted; entry.BackgroundColor = SocialUi.Surface;
      entry.MinimumHeightRequest = 48;
    }
    _date.TextColor = _time.TextColor = SocialUi.Ink;
    var form = new VerticalStackLayout { Spacing = 16, Padding = 22 };
    form.Children.Add(SocialUi.Button(SocialText.Get("social.back"), async () => await Navigation.PopAsync()));
    form.Children.Add(SocialUi.Text(SocialText.Get("social.create_night"), 26, true));
    form.Children.Add(_name); form.Children.Add(_place);
    form.Children.Add(SocialUi.Text(SocialText.Get("social.date_time"), 12)); form.Children.Add(_date); form.Children.Add(_time);
    form.Children.Add(SocialUi.Text(SocialText.Get("social.total_people"), 12)); form.Children.Add(_capacity);
    form.Children.Add(SocialUi.Text(SocialText.Get("social.minimum_age"), 12)); form.Children.Add(_minimum);
    form.Children.Add(SocialUi.Text(SocialText.Get("social.maximum_age"), 12)); form.Children.Add(_maximum);
    form.Children.Add(SocialUi.Text(SocialText.Get("social.party_rules"), 12));
    SemanticProperties.SetDescription(_minimum, SocialText.Get("social.minimum_age"));
    SemanticProperties.SetDescription(_maximum, SocialText.Get("social.maximum_age"));
    SemanticProperties.SetDescription(_date, SocialText.Get("social.date_time"));
    SemanticProperties.SetDescription(_time, SocialText.Get("social.date_time"));
    form.Children.Add(Status);
    form.Children.Add(SocialUi.Button(SocialText.Get("social.create_party"), () => Run(Create), true));
    Content = new ScrollView { Content = form };
  }
  private async Task Create()
  {
    if (!long.TryParse(_capacity.Text, out var total) || total < 2 || !int.TryParse(_minimum.Text, out var min) || min < 20 ||
        (!string.IsNullOrWhiteSpace(_maximum.Text) && !int.TryParse(_maximum.Text, out _)))
    { Status.Text = SocialText.Get("social.party_validation"); return; }
    int? max = string.IsNullOrWhiteSpace(_maximum.Text) ? null : int.Parse(_maximum.Text);
    var date = _date.Date ?? DateTime.Today;
    var time = _time.Time ?? new TimeSpan(20, 0, 0);
    var command = new CreatePartyCommand(_name.Text ?? "", null, _place.Text ?? "", DateOnly.FromDateTime(date),
      TimeOnly.FromTimeSpan(time), null, null, total, min, max, "Asia/Bangkok");
    var account = Session.AccountId;
    command = await CreationJournal.PrepareAsync(account, command, Ct);
    if (!Live || Session.AccountId != account) return;
    var party = Data(await Api.CreatePartyAsync(command, Ct));
    if (party is not null)
    {
      await CreationJournal.ConfirmedAsync(account, command.ClientCreationId!.Value, Ct);
      if (!Live || Session.AccountId != account) return;
      var navigation = Shell.Current.Navigation;
      await navigation.PushAsync(new PartyDetailPage(party.Id));
      navigation.RemovePage(this);
    }
  }
  protected override void ClearPrivateState() { _name.Text = _place.Text = ""; }

  private sealed class PartyCreationStorage : ISendJournalStorage
  {
    private static string Name(Guid account) => $"cozy.social.party.creation.{account:N}";
    public async Task<byte[]> KeyAsync(Guid account, CancellationToken ct)
    {
      var name = $"{Name(account)}.key";
      var stored = await GetAsync(name, ct);
      if (stored is not null) return Decode(stored);
      if (await GetAsync(Name(account), ct) is not null)
        throw new CryptographicException("The original party creation key is unavailable.");
      var key = RandomNumberGenerator.GetBytes(32);
      await SetAsync(name, Convert.ToBase64String(key), ct);
      return key;
    }
    public async Task<byte[]?> ReadAsync(Guid account, CancellationToken ct) =>
      await GetAsync(Name(account), ct) is { } stored ? Decode(stored) : null;
    public Task WriteAsync(Guid account, byte[] ciphertext, CancellationToken ct) =>
      SetAsync(Name(account), Convert.ToBase64String(ciphertext), ct);
    private static byte[] Decode(string stored)
    {
      try { return Convert.FromBase64String(stored); }
      catch (FormatException exception) { throw new CryptographicException("The party creation journal is invalid.", exception); }
    }
    private static async Task<string?> GetAsync(string name, CancellationToken ct)
    {
      try { ct.ThrowIfCancellationRequested(); return await SecureStorage.Default.GetAsync(name).WaitAsync(ct); }
      catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException)
      { throw new SendJournalStorageException(exception); }
#if ANDROID
      catch (Java.Security.GeneralSecurityException exception) { throw new SendJournalStorageException(exception); }
      catch (Java.Lang.SecurityException exception) { throw new SendJournalStorageException(exception); }
#endif
#if IOS
      catch (Foundation.NSErrorException exception) { throw new SendJournalStorageException(exception); }
#endif
    }
    private static async Task SetAsync(string name, string value, CancellationToken ct)
    {
      try { ct.ThrowIfCancellationRequested(); await SecureStorage.Default.SetAsync(name, value).WaitAsync(ct); }
      catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException)
      { throw new SendJournalStorageException(exception); }
#if ANDROID
      catch (Java.Security.GeneralSecurityException exception) { throw new SendJournalStorageException(exception); }
      catch (Java.Lang.SecurityException exception) { throw new SendJournalStorageException(exception); }
#endif
#if IOS
      catch (Foundation.NSErrorException exception) { throw new SendJournalStorageException(exception); }
#endif
    }
  }
}
