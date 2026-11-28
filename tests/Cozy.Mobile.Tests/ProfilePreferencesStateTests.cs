namespace Cozy.Mobile.Tests;

using System.Globalization;
using Cozy.Contracts.Features.Genres.GetGenres;
using Cozy.Contracts.Features.Profiles;
using Cozy.Contracts.Features.Profiles.DiscoverProfiles;
using Cozy.Contracts.Features.Profiles.UpdateOwnProfile;
using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Core.Auth;
using Cozy.Mobile.Tests.Fakes;
using Cozy.Mobile.Core.Profiles;
using Xunit;

public sealed partial class ProfilePreferencesTests
{
  [Fact]
  public async Task Editor_loads_real_choices_and_saves_selected_ids_with_loaded_version()
  {
    var own = Profile();
    var second = Guid.NewGuid();
    var api = new ProfileApiFake(own);
    var genres = Genres(own.GenreIds[0], second);
    var store = await SignedIn();
    using var editor = CreateEditor(api, genres, store);
    var model = editor;
    await (Task)model.LoadAsync();
    Assert.Equal("Real bio", (string)model.Bio);
    Assert.Equal(7L, (long?)model.LoadedExpectedVersion);
    var choices = model.GenreChoices.ToArray();
    Assert.True((bool)choices[0].IsSelected);
    choices[0].IsSelected = false;
    choices[1].IsSelected = true;
    model.DisplayName = "ชื่อ 🎵";
    model.Bio = "My edits";
    model.SelectedDate = new DateTime(2009, 2, 14, 0, 0, 0, DateTimeKind.Local);
    await (Task)model.SaveAsync();
    Assert.Equal([second], api.LastCommand!.GenreIds);
    Assert.Equal(7L, api.LastCommand.ExpectedVersion);
    Assert.Equal(new DateOnly(2009, 2, 14), api.LastCommand.BirthDate);
    Assert.Equal("My edits", api.LastCommand.Bio);
    Assert.True((bool)model.IsLoaded);
    Assert.Equal(8L, (long?)model.LoadedExpectedVersion);
  }

  [Fact]
  public async Task Conflict_keeps_local_edits_and_expected_version_until_explicit_reload()
  {
    var own = Profile();
    var api = new ProfileApiFake(own) { SaveResult = ApiResult<OwnProfileDto>.Fail(409, "Conflict", httpStatus: 409) };
    using var editor = CreateEditor(api, Genres(own.GenreIds[0]), await SignedIn());
    var model = editor;
    await (Task)model.LoadAsync();
    model.DisplayName = "Local edits";
    model.Bio = "Keep this";
    await (Task)model.SaveAsync();
    Assert.True((bool)model.IsStale);
    Assert.True((bool)model.HasError);
    Assert.Equal("Local edits", (string)model.DisplayName);
    Assert.Equal("Keep this", (string)model.Bio);
    Assert.Equal(7L, (long?)model.LoadedExpectedVersion);
    await (Task)model.SaveAsync();
    Assert.Equal(1, api.SaveCalls);
    api.Own = own with { DisplayName = "Server edit", Version = 9 };
    await (Task)model.ReloadAsync();
    Assert.False((bool)model.IsStale);
    Assert.Equal("Server edit", (string)model.DisplayName);
    Assert.Equal(9L, (long?)model.LoadedExpectedVersion);
  }

  [Fact]
  public async Task Old_load_and_save_cannot_publish_state_after_account_switch()
  {
    var own = Profile();
    var store = await SignedIn();
    var slow = new TaskCompletionSource<ApiResult<OwnProfileDto>>(TaskCreationOptions.RunContinuationsAsynchronously);
    var api = new ProfileApiFake(own) { Get = _ => slow.Task };
    using var editor = CreateEditor(api, Genres(own.GenreIds[0]), store);
    var model = editor;
    var load = (Task)model.LoadAsync();
    await store.SetTokenAsync("other");
    slow.SetResult(ApiResult<OwnProfileDto>.Ok(own));
    await load;
    Assert.False((bool)model.IsLoaded);
    Assert.Equal("", (string)model.DisplayName);
    Assert.Null((DateOnly?)model.BirthDate);
    api.Get = null;
    api.Own = own with { UserId = Guid.NewGuid(), DisplayName = "Other" };
    await (Task)model.LoadAsync();
    Assert.Equal("Other", (string)model.DisplayName);
    var saving = new TaskCompletionSource<ApiResult<OwnProfileDto>>(TaskCreationOptions.RunContinuationsAsynchronously);
    api.Save = _ => saving.Task;
    model.Bio = "private draft";
    var save = (Task)model.SaveAsync();
    await store.ClearAsync();
    saving.SetResult(ApiResult<OwnProfileDto>.Ok(own with { Version = 10 }));
    await save;
    Assert.False((bool)model.IsLoaded);
    Assert.Equal("", (string)model.Bio);
    Assert.Empty((IEnumerable<object>)model.GenreChoices);
  }

  [Fact]
  public async Task Profile_outage_and_storage_failure_are_visible_without_logging_out()
  {
    var store = await SignedIn();
    var api = new ProfileApiFake(Profile()) { Get = _ => throw new HttpRequestException("offline") };
    using var editor = CreateEditor(api, Genres(Guid.NewGuid()), store);
    var model = editor;
    await (Task)model.LoadAsync();
    Assert.True((bool)model.HasError);
    Assert.False((bool)model.IsLoaded);
    Assert.Equal("session", await store.GetTokenAsync());
    using var storageEditor = CreateEditor(api, Genres(Guid.NewGuid()), new UnavailableStore());
    var storageModel = storageEditor;
    await (Task)storageModel.LoadAsync();
    Assert.True((bool)storageModel.HasError);
  }

  [Fact]
  public async Task Date_only_uses_gregorian_value_with_Thai_Buddhist_display_and_nullable_DOB()
  {
    var culture = CultureInfo.CurrentCulture;
    try
    {
      var thai = (CultureInfo)CultureInfo.GetCultureInfo("th-TH").Clone();
      thai.DateTimeFormat.Calendar = new GregorianCalendar();
      CultureInfo.CurrentCulture = thai;
      var own = Profile();
      var api = new ProfileApiFake(own);
      using var editor = CreateEditor(api, Genres(own.GenreIds[0]), await SignedIn());
      var model = editor;
      await (Task)model.LoadAsync();
      model.SelectedDate = new DateTime(2009, 2, 14, 0, 0, 0, DateTimeKind.Local);
      Assert.Equal(new DateOnly(2009, 2, 14), (DateOnly?)model.BirthDate);
      Assert.Contains("2552", (string)model.BirthDateText);
      Assert.Equal("d/M/'2552'", model.BirthDateFormat);
      model.SelectedDate = null;
      await (Task)model.SaveAsync();
      Assert.Null(api.LastCommand!.BirthDate);
      Assert.Equal(1, api.SaveCalls);
    }
    finally { CultureInfo.CurrentCulture = culture; }
  }

  [Theory]
  [InlineData(true, false, "Required")]
  [InlineData(false, true, "Required")]
  [InlineData(false, false, "Complete")]
  public async Task Completion_uses_server_flags_not_age_or_auth_success(bool preferences, bool birthDate, string expected)
  {
    var api = new ProfileApiFake(Profile(preferences, birthDate) with { BirthDate = new DateOnly(2010, 1, 1) });
    using var completion = CreateCompletion(api, await SignedIn());
    var coordinator = completion;
    var result = await coordinator.CheckAsync("session", 4L, (Func<long, bool>)(generation => generation == 4), CancellationToken.None);
    Assert.Equal(expected, (string)result.State.ToString());
  }

  [Fact]
  public async Task Completion_outage_retains_valid_token_and_old_generation_never_routes()
  {
    var store = await SignedIn();
    var api = new ProfileApiFake(Profile()) { Get = _ => throw new HttpRequestException() };
    using var completion = CreateCompletion(api, store);
    var coordinator = completion;
    var retry = await coordinator.CheckAsync("session", 1L, (Func<long, bool>)(_ => true), CancellationToken.None);
    Assert.Equal("RetryRequired", (string)retry.State.ToString());
    Assert.Equal("session", await store.GetTokenAsync());
    var response = new TaskCompletionSource<ApiResult<OwnProfileDto>>(TaskCreationOptions.RunContinuationsAsynchronously);
    api.Get = _ => response.Task;
    var generation = 1L;
    var pending = coordinator.CheckAsync("session", 1L, (Func<long, bool>)(g => g == generation), CancellationToken.None);
    generation++;
    await store.SetTokenAsync("other");
    response.SetResult(ApiResult<OwnProfileDto>.Ok(api.Own));
    var superseded = await pending;
    Assert.Equal("Superseded", (string)superseded.State.ToString());
    Assert.Equal("other", await store.GetTokenAsync());
  }

  [Fact]
  public async Task Queued_account_change_cannot_leave_old_private_fields_after_new_load_failure()
  {
    var store = await SignedIn();
    var own = Profile();
    var api = new ProfileApiFake(own);
    var context = new QueuedContext();
    var previous = SynchronizationContext.Current;
    ProfileEditorViewModel editor;
    try
    {
      SynchronizationContext.SetSynchronizationContext(context);
      editor = new(api, Genres(own.GenreIds[0]), store, TimeProvider.System);
    }
    finally { SynchronizationContext.SetSynchronizationContext(previous); }
    using (editor)
    {
      await editor.LoadAsync();
      await store.SetTokenAsync("other");
      api.Get = _ => throw new HttpRequestException("offline");
      await editor.LoadAsync();
      Assert.False(editor.IsLoaded);
      Assert.Equal("", editor.DisplayName);
      Assert.Null(editor.BirthDate);
      Assert.Empty(editor.GenreChoices);
      context.Drain();
      Assert.True(editor.HasError);
    }
  }

  [Fact]
  public async Task Save_event_requires_real_PUT_success_and_cancellation_keeps_unconfirmed_edits()
  {
    var own = Profile();
    var api = new ProfileApiFake(own);
    using var editor = new ProfileEditorViewModel(api, Genres(own.GenreIds[0]), await SignedIn(), TimeProvider.System);
    var events = 0;
    editor.Saved += (_, _) => events++;
    await editor.LoadAsync();
    Assert.Equal(0, events);
    editor.Bio = "Draft";
    var slow = new TaskCompletionSource<ApiResult<OwnProfileDto>>(TaskCreationOptions.RunContinuationsAsynchronously);
    api.Save = _ => slow.Task;
    var saving = editor.SaveAsync();
    editor.CancelPendingWork();
    slow.SetResult(ApiResult<OwnProfileDto>.Ok(own with { Bio = "Draft", Version = 8 }));
    await saving;
    Assert.Equal(0, events);
    Assert.Equal("Draft", editor.Bio);
    Assert.Equal(7, editor.LoadedExpectedVersion);
    Assert.True(editor.HasError);
    api.Save = null;
    await editor.SaveAsync();
    Assert.Equal(1, events);
  }

  [Fact]
  public async Task Completion_mode_cannot_save_missing_required_birth_date_and_signal_completion()
  {
    var own = Profile(birthDate: true) with { BirthDate = null };
    var api = new ProfileApiFake(own);
    using var editor = CreateEditor(api, Genres(own.GenreIds[0]), await SignedIn());
    ConfigureCompletion(editor);
    var completed = 0;
    editor.Saved += (_, _) => completed++;
    await editor.LoadAsync();
    await editor.SaveAsync();
    Assert.Equal(0, completed);
    Assert.Equal(0, api.SaveCalls);
    Assert.True(editor.IsLoaded);
    Assert.Null(editor.BirthDate);
    Assert.Equal(ProfileText.Get("profile.birth_date.required"), editor.BirthDateLabel);
    Assert.Equal(ProfileText.Get("profile.completion.required.birth_date"), editor.Error);
  }

  [Theory]
  [InlineData(false, true, "profile.completion.required.birth_date")]
  [InlineData(true, false, "profile.completion.required.preferences")]
  [InlineData(true, true, "profile.completion.required.both")]
  public async Task Completion_mode_requires_returned_PUT_flags_to_be_complete(bool preferences, bool birthDate, string messageKey)
  {
    var own = Profile();
    var response = own with { Version = 8, NeedsPreferences = preferences, NeedsBirthDate = birthDate,
      BirthDate = birthDate ? null : own.BirthDate, GenreIds = preferences ? [] : own.GenreIds };
    var api = new ProfileApiFake(own) { SaveResult = ApiResult<OwnProfileDto>.Ok(response) };
    using var editor = CreateEditor(api, Genres(own.GenreIds[0]), await SignedIn());
    ConfigureCompletion(editor);
    var completed = 0;
    editor.Saved += (_, _) => completed++;
    await editor.LoadAsync();
    await editor.SaveAsync();
    Assert.Equal(1, api.SaveCalls);
    Assert.Equal(0, completed);
    Assert.Equal(8, editor.LoadedExpectedVersion);
    Assert.Equal(ProfileText.Get(messageKey), editor.Error);
  }

  [Fact]
  public async Task Completion_mode_advances_only_after_required_data_is_saved_without_age_twenty_restriction()
  {
    var own = Profile(birthDate: true) with { BirthDate = null };
    var api = new ProfileApiFake(own);
    using var editor = CreateEditor(api, Genres(own.GenreIds[0]), await SignedIn());
    ConfigureCompletion(editor);
    ProfileSavedEventArgs? saved = null;
    editor.Saved += (_, args) => saved = args;
    await editor.LoadAsync();
    editor.BirthDate = new DateOnly(2010, 1, 1);
    await editor.SaveAsync();
    Assert.NotNull(saved);
    Assert.False(ProfileCompletionCoordinator.RequiresCompletion(saved.Profile));
    Assert.Equal(new DateOnly(2010, 1, 1), saved.Profile.BirthDate);
    Assert.Null(editor.Error);
  }

  [Fact]
  public async Task Ordinary_editing_keeps_nullable_DOB_and_authoritative_remaining_flags()
  {
    var own = Profile(birthDate: true) with { BirthDate = null };
    var api = new ProfileApiFake(own);
    using var editor = CreateEditor(api, Genres(own.GenreIds[0]), await SignedIn());
    ProfileSavedEventArgs? saved = null;
    editor.Saved += (_, args) => saved = args;
    await editor.LoadAsync();
    await editor.SaveAsync();
    Assert.NotNull(saved);
    Assert.Null(api.LastCommand!.BirthDate);
    Assert.True(saved.Profile.NeedsBirthDate);
    Assert.Equal(ProfileText.BirthDate, editor.BirthDateLabel);
    Assert.Null(editor.Error);
  }

  private static void ConfigureCompletion(ProfileEditorViewModel editor)
  {
    var method = typeof(ProfileEditorViewModel).GetMethod("ConfigureCompletion");
    Assert.NotNull(method);
    method.Invoke(editor, ["session"]);
  }

  private sealed class QueuedContext : SynchronizationContext
  {
    private readonly Queue<(SendOrPostCallback Callback, object? State)> _pending = [];
    public override void Post(SendOrPostCallback callback, object? state) => _pending.Enqueue((callback, state));
    public void Drain()
    {
      while (_pending.TryDequeue(out var item)) item.Callback(item.State);
    }
  }

  [Fact]
  public async Task Disposed_completion_never_fetches_or_routes()
  {
    var api = new ProfileApiFake(Profile());
    var completion = CreateCompletion(api, await SignedIn());
    completion.Dispose();
    var result = await completion.CheckAsync("session", 1, _ => true, TestContext.Current.CancellationToken);
    Assert.Equal(ProfileCompletionState.Superseded, result.State);
    Assert.Equal(0, api.GetCalls);
  }

  [Fact]
  public async Task Validation_counts_Unicode_points_and_rejects_future_date_and_no_genres()
  {
    var own = Profile();
    var api = new ProfileApiFake(own);
    using var editor = CreateEditor(api, Genres(own.GenreIds[0]), await SignedIn());
    await editor.LoadAsync();
    editor.DisplayName = string.Concat(Enumerable.Repeat("🎵", 80));
    await editor.SaveAsync();
    Assert.Equal(1, api.SaveCalls);
    editor.DisplayName += "🎵";
    await editor.SaveAsync();
    Assert.Equal(1, api.SaveCalls);
    Assert.True(editor.HasError);
    editor.DisplayName = "Member";
    editor.BirthDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1);
    await editor.SaveAsync();
    Assert.Equal(1, api.SaveCalls);
    editor.BirthDate = null;
    editor.GenreChoices[0].IsSelected = false;
    await editor.SaveAsync();
    Assert.Equal(1, api.SaveCalls);
  }

  [Fact]
  public async Task Unexpected_editor_load_fault_propagates_without_retry_or_private_logging()
  {
    var own = Profile();
    var fault = new InvalidOperationException("private DOB 2009-02-14 token secret");
    var api = new ProfileApiFake(own) { Get = _ => throw fault };
    using var editor = new ProfileEditorViewModel(api, Genres(own.GenreIds[0]), await SignedIn(), TimeProvider.System);
    Assert.Same(fault, await Assert.ThrowsAsync<InvalidOperationException>(editor.LoadAsync));
    Assert.False(editor.IsBusy);
    Assert.Null(editor.Error);
  }

  [Fact]
  public async Task Unexpected_editor_save_fault_propagates_and_keeps_unconfirmed_draft()
  {
    var own = Profile();
    var fault = new NullReferenceException("programming fault");
    var api = new ProfileApiFake(own) { Save = _ => throw fault };
    using var editor = CreateEditor(api, Genres(own.GenreIds[0]), await SignedIn());
    await editor.LoadAsync();
    editor.Bio = "Keep draft";
    Assert.Same(fault, await Assert.ThrowsAsync<NullReferenceException>(editor.SaveAsync));
    Assert.Equal("Keep draft", editor.Bio);
    Assert.False(editor.IsBusy);
    Assert.Null(editor.Error);
  }

  [Fact]
  public async Task Unexpected_completion_fault_is_not_retry_required()
  {
    var fault = new InvalidOperationException("programming fault");
    var api = new ProfileApiFake(Profile()) { Get = _ => throw fault };
    using var completion = CreateCompletion(api, await SignedIn());
    Assert.Same(fault, await Assert.ThrowsAsync<InvalidOperationException>(() =>
      completion.CheckAsync("session", 1, _ => true, TestContext.Current.CancellationToken)));
  }

  [Theory]
  [InlineData("network", "profile.error.network")]
  [InlineData("timeout", "profile.error.timeout")]
  [InlineData("storage", "profile.error.storage")]
  public async Task Expected_failures_remain_visible_without_clearing_valid_session(string failure, string messageKey)
  {
    var store = await SignedIn();
    var api = new ProfileApiFake(Profile())
    {
      Get = _ => throw failure switch
      {
        "network" => new HttpRequestException("untrusted transport detail"),
        "timeout" => new OperationCanceledException("untrusted timeout detail"),
        _ => new AuthStoreException("untrusted storage detail")
      }
    };
    using var editor = CreateEditor(api, Genres(api.Own.GenreIds[0]), store);
    await editor.LoadAsync();
    Assert.Equal(ProfileText.Get(messageKey), editor.Error);
    using var completion = CreateCompletion(api, store);
    var result = await completion.CheckAsync("session", 1, _ => true, TestContext.Current.CancellationToken);
    Assert.Equal(ProfileCompletionState.RetryRequired, result.State);
    Assert.Equal(ProfileText.Get(messageKey), result.Error);
    Assert.Equal("session", await store.GetTokenAsync());
  }

  private static ProfileEditorViewModel CreateEditor(ProfileApiFake profiles, FakeCozyApi genres, IAuthStore store) =>
    new(profiles, genres, store, TimeProvider.System);

  private static ProfileCompletionCoordinator CreateCompletion(ProfileApiFake profiles, IAuthStore store) =>
    new(profiles, store);

  private static FakeCozyApi Genres(params Guid[] ids) =>
    new() { GenresResult = ApiResult<GetGenresResponse>.Ok(new(ids.Select((id, index) => new GenreDto(id, $"genre-{index}", $"Genre {index}")).ToArray())) };

  private static async Task<InMemoryAuthStore> SignedIn()
  {
    var store = new InMemoryAuthStore();
    await store.SetTokenAsync("session");
    return store;
  }

  internal sealed class ProfileApiFake(OwnProfileDto own) : IProfilesApi
  {
    public OwnProfileDto Own { get; set; } = own;
    public Func<CancellationToken, Task<ApiResult<OwnProfileDto>>>? Get { get; set; }
    public Func<CancellationToken, Task<ApiResult<OwnProfileDto>>>? Save { get; set; }
    public ApiResult<OwnProfileDto>? SaveResult { get; set; }
    public UpdateOwnProfileCommand? LastCommand { get; private set; }
    public int SaveCalls { get; private set; }
    public int GetCalls { get; private set; }
    public Task<ApiResult<OwnProfileDto>> GetOwnProfileAsync(CancellationToken cancellationToken = default)
    {
      GetCalls++;
      return Get?.Invoke(cancellationToken) ?? Task.FromResult(ApiResult<OwnProfileDto>.Ok(Own));
    }
    public Task<ApiResult<OwnProfileDto>> UpdateOwnProfileAsync(UpdateOwnProfileCommand command, CancellationToken cancellationToken = default)
    {
      SaveCalls++;
      LastCommand = command;
      if (Save is not null) return Save(cancellationToken);
      if (SaveResult is not null) return Task.FromResult(SaveResult);
      Own = Own with { DisplayName = command.DisplayName, Bio = command.Bio, BirthDate = command.BirthDate,
        GenreIds = command.GenreIds, Version = command.ExpectedVersion + 1, NeedsPreferences = false, NeedsBirthDate = command.BirthDate is null };
      return Task.FromResult(ApiResult<OwnProfileDto>.Ok(Own));
    }
    public Task<ApiResult<DiscoveryPage>> DiscoverAsync(DiscoverProfilesQuery query, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<ApiResult<PublicProfileDto>> GetPublicProfileAsync(Guid userId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
  }

  private sealed class UnavailableStore : IAuthStore
  {
    public event EventHandler? Changed { add { } remove { } }
    public Task<string?> GetTokenAsync() => throw new AuthStoreException("unavailable");
    public Task SetTokenAsync(string token) => throw new NotSupportedException();
    public Task ClearAsync() => throw new NotSupportedException();
    public Task<bool> ClearIfCurrentAsync(string expectedToken) => throw new NotSupportedException();
  }
}
