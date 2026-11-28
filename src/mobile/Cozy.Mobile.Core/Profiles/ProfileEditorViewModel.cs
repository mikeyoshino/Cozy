namespace Cozy.Mobile.Core.Profiles;

using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cozy.Contracts.Features.Genres.GetGenres;
using Cozy.Contracts.Features.Profiles;
using Cozy.Contracts.Features.Profiles.UpdateOwnProfile;
using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Core.Auth;
using Cozy.Mobile.Core.Mvvm;

public sealed class GenreChoice(GenreDto genre) : ObservableObject
{
  private bool _isSelected;
  public Guid Id { get; } = genre.Id;
  public string Name { get; } = genre.Name;
  public bool IsSelected { get => _isSelected; set => SetProperty(ref _isSelected, value); }
}

public sealed class ProfileSavedEventArgs(OwnProfileDto profile, string expectedToken) : EventArgs
{
  public OwnProfileDto Profile { get; } = profile;
  public string ExpectedToken { get; } = expectedToken;
}

public sealed class ProfileEditorViewModel : BaseViewModel, IDisposable
{
  private readonly IProfilesApi _profiles;
  private readonly ICozyApi _api;
  private readonly ProfileAccountScope _scope;
  private readonly TimeProvider _timeProvider;
  private string _displayName = "";
  private string _bio = "";
  private DateOnly? _birthDate;
  private long? _loadedExpectedVersion;
  private Guid? _loadedUserId;
  private string? _loadedToken;
  private bool _isLoaded;
  private bool _isStale;
  private bool _isCompletionMode;
  private bool _needsPreferences;
  private bool _needsBirthDate;
  private bool _disposed;
  private long _stateIdentityVersion;

  public ProfileEditorViewModel(IProfilesApi profiles, ICozyApi api, IAuthStore store, TimeProvider timeProvider)
  {
    _profiles = profiles;
    _api = api;
    _scope = new(store);
    _scope.Invalidated += OnAccountChanged;
    _timeProvider = timeProvider;
    SaveCommand = new AsyncRelayCommand(SaveAsync, () => CanSave);
    RetryCommand = new AsyncRelayCommand(LoadAsync, () => !IsBusy && !IsLoaded);
    ReloadCommand = new AsyncRelayCommand(ReloadAsync, () => !IsBusy);
    CancelWorkCommand = new RelayCommand(CancelPendingWork, () => IsBusy);
    ClearDateCommand = new RelayCommand(() => BirthDate = null);
    PropertyChanged += OnStateChanged;
  }

  public event EventHandler<ProfileSavedEventArgs>? Saved;
  public string? ExpectedToken { private get; set; }
  public bool IsCompletionMode
  {
    get => _isCompletionMode;
    private set { if (SetProperty(ref _isCompletionMode, value)) OnPropertyChanged(nameof(BirthDateLabel)); }
  }
  public bool NeedsPreferences { get => _needsPreferences; private set => SetProperty(ref _needsPreferences, value); }
  public bool NeedsBirthDate
  {
    get => _needsBirthDate;
    private set { if (SetProperty(ref _needsBirthDate, value)) OnPropertyChanged(nameof(BirthDateLabel)); }
  }
  public string BirthDateLabel => IsCompletionMode && NeedsBirthDate
    ? ProfileText.Get("profile.birth_date.required")
    : ProfileText.BirthDate;
  public ObservableCollection<GenreChoice> GenreChoices { get; } = [];
  public IReadOnlyCollection<Guid> SelectedGenreIds => GenreChoices.Where(choice => choice.IsSelected).Select(choice => choice.Id).Distinct().ToArray();
  public string DisplayName { get => _displayName; set => SetProperty(ref _displayName, value); }
  public string Bio { get => _bio; set => SetProperty(ref _bio, value); }
  private string _favoriteArtists = "";
  private bool _favoriteArtistsLoaded;
  public string FavoriteArtists { get => _favoriteArtists; set => SetProperty(ref _favoriteArtists, value); }
  public DateOnly? BirthDate
  {
    get => _birthDate;
    set
    {
      if (!SetProperty(ref _birthDate, value)) return;
      OnPropertyChanged(nameof(SelectedDate));
      OnPropertyChanged(nameof(BirthDateText));
      OnPropertyChanged(nameof(BirthDateFormat));
    }
  }
  public DateTime? SelectedDate
  {
    get => BirthDate?.ToDateTime(TimeOnly.MinValue);
    set => BirthDate = value is { } selectedDate ? DateOnly.FromDateTime(selectedDate) : null;
  }
  // Android can resolve th-TH with a Gregorian default calendar. Keep the native
  // picker value Gregorian, but explicitly format its Thai display year.
  public string BirthDateFormat => BirthDate is { } date && CultureInfo.CurrentCulture.TwoLetterISOLanguageName == "th"
    ? FormattableString.Invariant($"d/M/'{new ThaiBuddhistCalendar().GetYear(date.ToDateTime(TimeOnly.MinValue))}'")
    : "d";
  public string BirthDateText => BirthDate?.ToDateTime(TimeOnly.MinValue).ToString(BirthDateFormat, CultureInfo.CurrentCulture) ?? ProfileText.Get("profile.birth_date.none");
  public DateTime MaximumDate => _timeProvider.GetUtcNow().UtcDateTime.Date;
  public long? LoadedExpectedVersion { get => _loadedExpectedVersion; private set => SetProperty(ref _loadedExpectedVersion, value); }
  public bool IsLoaded { get => _isLoaded; private set => SetProperty(ref _isLoaded, value); }
  public bool IsStale { get => _isStale; private set => SetProperty(ref _isStale, value); }
  public bool CanSave => IsLoaded && !IsBusy && !IsStale;
  public bool CanRetry => !IsLoaded && !IsBusy;
  public AsyncRelayCommand SaveCommand { get; }
  public AsyncRelayCommand RetryCommand { get; }
  public AsyncRelayCommand ReloadCommand { get; }
  public RelayCommand CancelWorkCommand { get; }
  public RelayCommand ClearDateCommand { get; }
  public void ConfigureCompletion(string expectedToken)
  {
    ExpectedToken = expectedToken;
    IsCompletionMode = true;
  }

  public void ShowRemainingRequirements(OwnProfileDto profile)
  {
    if (IsCompletionMode && profile.UserId == _loadedUserId)
      Error = ProfileCompletionCoordinator.RemainingRequirement(profile);
  }
  public override Task OnAppearingAsync()
  {
    SynchronizeAccount();
    return IsLoaded ? Task.CompletedTask : LoadAsync();
  }

  public Task LoadAsync() => ExecuteAsync(async request =>
  {
    var ownTask = _profiles.GetOwnProfileAsync(request.CancellationToken);
    var genresTask = _api.GetGenresAsync(request.CancellationToken);
    await Task.WhenAll(ownTask, genresTask);
    if (!await _scope.IsCurrentAsync(request)) return;
    var own = await ownTask;
    var genres = await genresTask;
    if (!own.Success || own.Data is null || !genres.Success || genres.Data is null)
    {
      Error = ProfileText.Get("profile.error.load");
      return;
    }
    ClearChoices();
    foreach (var genre in genres.Data.Genres.Where(genre => genre.Id != Guid.Empty).DistinctBy(genre => genre.Id))
    {
      var choice = new GenreChoice(genre) { IsSelected = own.Data.GenreIds.Contains(genre.Id) };
      choice.PropertyChanged += OnChoiceChanged;
      GenreChoices.Add(choice);
    }
    Apply(own.Data, request.Token!);
    OnPropertyChanged(nameof(SelectedGenreIds));
  });

  public Task ReloadAsync() => LoadAsync();

  public Task SaveAsync()
  {
    SynchronizeAccount();
    if (!CanSave) return Task.CompletedTask;
    var ids = SelectedGenreIds.ToArray();
    var name = DisplayName.Trim();
    var bio = Bio.Trim();
    if (IsCompletionMode && ProfileCompletionCoordinator.RemainingRequirement(
          NeedsPreferences && ids.Length == 0, NeedsBirthDate && BirthDate is null) is { } remaining)
    {
      Error = remaining;
      return Task.CompletedTask;
    }
    if (name.EnumerateRunes().Count() is < 1 or > 80 || bio.EnumerateRunes().Count() > 500 ||
        ids.Length == 0 || ids.Any(id => id == Guid.Empty) ||
        BirthDate > DateOnly.FromDateTime(_timeProvider.GetUtcNow().UtcDateTime))
    {
      Error = ProfileText.Get("profile.error.validation");
      return Task.CompletedTask;
    }
    var command = new UpdateOwnProfileCommand(name, bio, BirthDate, ids, LoadedExpectedVersion!.Value,
      _favoriteArtistsLoaded || FavoriteArtists.Length > 0
        ? FavoriteArtists.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) : null);
    return ExecuteAsync(async request =>
    {
      if (!string.Equals(request.Token, _loadedToken, StringComparison.Ordinal)) { ClearState(); return; }
      var response = await _profiles.UpdateOwnProfileAsync(command, request.CancellationToken);
      if (!await _scope.IsCurrentAsync(request)) return;
      if (response.HttpStatus == 409)
      {
        IsStale = true;
        Error = ProfileText.Get("profile.error.conflict");
        return;
      }
      if (!response.Success || response.Data is null || response.Data.UserId != _loadedUserId)
      {
        Error = ProfileText.Get(response.HttpStatus == 400 ? "profile.error.validation" : "profile.error.save");
        return;
      }
      Apply(response.Data, request.Token!);
      foreach (var choice in GenreChoices) choice.IsSelected = response.Data.GenreIds.Contains(choice.Id);
      if (IsCompletionMode && ProfileCompletionCoordinator.RequiresCompletion(response.Data))
      {
        ShowRemainingRequirements(response.Data);
        return;
      }
      Saved?.Invoke(this, new(response.Data, request.Token!));
    });
  }

  private async Task ExecuteAsync(Func<ProfileAccountRequest, Task> action)
  {
    SynchronizeAccount();
    if (_disposed || IsBusy) return;
    var request = _scope.Begin();
    IsBusy = true;
    Error = null;
    try
    {
      if (!await _scope.CaptureTokenAsync(request, ExpectedToken))
      {
        if (_scope.IsCurrent(request)) { ClearState(); Error = ProfileText.Get("profile.error.session"); }
        return;
      }
      await action(request);
    }
    catch (OperationCanceledException) when (request.CancellationToken.IsCancellationRequested) { }
    catch (HttpRequestException)
    {
      if (_scope.IsCurrent(request)) Error = ProfileText.Get("profile.error.network");
    }
    catch (OperationCanceledException)
    {
      if (_scope.IsCurrent(request)) Error = ProfileText.Get("profile.error.timeout");
    }
    catch (AuthStoreException)
    {
      if (_scope.IsCurrent(request)) Error = ProfileText.Get("profile.error.storage");
    }
    finally
    {
      if (_scope.IsCurrent(request)) IsBusy = false;
    }
  }

  private void Apply(OwnProfileDto profile, string token)
  {
    DisplayName = profile.DisplayName;
    Bio = profile.Bio;
    FavoriteArtists = string.Join(", ", profile.FavoriteArtists ?? []);
    _favoriteArtistsLoaded = profile.FavoriteArtists is not null;
    BirthDate = profile.BirthDate;
    NeedsPreferences = profile.NeedsPreferences;
    NeedsBirthDate = profile.NeedsBirthDate;
    LoadedExpectedVersion = profile.Version;
    _loadedUserId = profile.UserId;
    _loadedToken = token;
    IsLoaded = true;
    IsStale = false;
  }

  public void CancelPendingWork()
  {
    _scope.Cancel();
    IsBusy = false;
    Error = ProfileText.Get("profile.error.cancelled");
  }

  private void OnChoiceChanged(object? sender, PropertyChangedEventArgs args) => OnPropertyChanged(nameof(SelectedGenreIds));
  private void OnStateChanged(object? sender, PropertyChangedEventArgs args)
  {
    if (args.PropertyName is not (nameof(IsBusy) or nameof(IsLoaded) or nameof(IsStale))) return;
    OnPropertyChanged(nameof(CanSave));
    OnPropertyChanged(nameof(CanRetry));
    SaveCommand.NotifyCanExecuteChanged();
    RetryCommand.NotifyCanExecuteChanged();
    ReloadCommand.NotifyCanExecuteChanged();
    CancelWorkCommand.NotifyCanExecuteChanged();
  }
  private void OnAccountChanged(object? sender, EventArgs args) => SynchronizeAccount();
  private void SynchronizeAccount()
  {
    var version = _scope.IdentityVersion;
    if (_stateIdentityVersion == version) return;
    ClearState();
    _stateIdentityVersion = version;
  }
  private void ClearChoices()
  {
    foreach (var choice in GenreChoices) choice.PropertyChanged -= OnChoiceChanged;
    GenreChoices.Clear();
  }
  private void ClearState()
  {
    IsBusy = false;
    IsLoaded = false;
    IsStale = false;
    NeedsPreferences = false;
    NeedsBirthDate = false;
    DisplayName = "";
    Bio = "";
    FavoriteArtists = "";
    _favoriteArtistsLoaded = false;
    BirthDate = null;
    LoadedExpectedVersion = null;
    _loadedUserId = null;
    _loadedToken = null;
    ClearChoices();
    Error = null;
  }
  public void Dispose()
  {
    if (_disposed) return;
    _disposed = true;
    _scope.Invalidated -= OnAccountChanged;
    _scope.Dispose();
    ClearState();
    PropertyChanged -= OnStateChanged;
    Saved = null;
  }
}
