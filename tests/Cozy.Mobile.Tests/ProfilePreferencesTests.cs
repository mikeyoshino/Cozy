namespace Cozy.Mobile.Tests;

using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Cozy.Contracts.Features.Profiles;
using Cozy.Contracts.Features.Profiles.DiscoverProfiles;
using Cozy.Contracts.Features.Profiles.UpdateOwnProfile;
using Cozy.Mobile.Core.Api;
using Xunit;

public sealed partial class ProfilePreferencesTests
{
  [Fact]
  public async Task Targeted_port_uses_authoritative_get_put_and_date_only_body()
  {
    var port = typeof(CozyApi).Assembly.GetType("Cozy.Mobile.Core.Api.IProfilesApi");
    Assert.NotNull(port);
    Assert.DoesNotContain(typeof(ICozyApi).GetMethods(), method => method.Name == "GetOwnProfileAsync");
    var own = Profile();
    using var handler = new RecordingHandler(own);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://cozy.test/") };
    var api = new CozyApi(http);
    var get = await Invoke<ApiResult<OwnProfileDto>>(port, api, "GetOwnProfileAsync", CancellationToken.None);
    Assert.Equal(own.UserId, get.Data!.UserId);
    Assert.Equal("GET api/v1/me/profile", handler.Requests[0]);

    var command = new UpdateOwnProfileCommand("ชื่อ 🎵", "Bio", new DateOnly(2009, 2, 14), own.GenreIds, 7);
    var result = await Invoke<ApiResult<OwnProfileDto>>(port, api, "UpdateOwnProfileAsync", command, CancellationToken.None);
    Assert.True(result.Success);
    Assert.Equal("PUT api/v1/me/profile", handler.Requests[1]);
    using var body = JsonDocument.Parse(handler.Body!);
    Assert.Equal("2009-02-14", body.RootElement.GetProperty("birthDate").GetString());
    Assert.Equal(7, body.RootElement.GetProperty("expectedVersion").GetInt64());
    Assert.Equal(own.GenreIds[0], body.RootElement.GetProperty("genreIds")[0].GetGuid());
  }

  [Fact]
  public async Task Discovery_preserves_empty_page_cursor_and_public_profile_route()
  {
    var port = typeof(CozyApi).Assembly.GetType("Cozy.Mobile.Core.Api.IProfilesApi");
    Assert.NotNull(port);
    using var handler = new RecordingHandler(new DiscoveryPage([], "next+cursor/="));
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://cozy.test/") };
    var api = new CozyApi(http);
    var page = await Invoke<ApiResult<DiscoveryPage>>(port, api, "DiscoverAsync",
      new DiscoverProfilesQuery("old+cursor/=", 12), CancellationToken.None);
    Assert.Empty(page.Data!.Items);
    Assert.Equal("next+cursor/=", page.Data.NextCursor);
    Assert.Equal("GET api/v1/profiles/discover?limit=12&cursor=old%2Bcursor%2F%3D", handler.Requests[0]);
    var id = Guid.NewGuid();
    handler.Response = new PublicProfileDto(id, "Member", "", null, null, [], []);
    var profile = await Invoke<ApiResult<PublicProfileDto>>(port, api, "GetPublicProfileAsync", id, CancellationToken.None);
    Assert.Equal(id, profile.Data!.UserId);
    Assert.Equal($"GET api/v1/profiles/{id:D}", handler.Requests[1]);
  }

  [Fact]
  public async Task Put_conflict_is_not_a_success()
  {
    var port = typeof(CozyApi).Assembly.GetType("Cozy.Mobile.Core.Api.IProfilesApi");
    Assert.NotNull(port);
    using var handler = new RecordingHandler(Profile()) { Status = HttpStatusCode.Conflict };
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://cozy.test/") };
    var result = await Invoke<ApiResult<OwnProfileDto>>(port, new CozyApi(http), "UpdateOwnProfileAsync",
      new UpdateOwnProfileCommand("Member", "", null, [Guid.NewGuid()], 7), CancellationToken.None);
    Assert.False(result.Success);
    Assert.Equal(409, result.HttpStatus);
    Assert.Null(result.Data);
  }

  [Fact]
  public void Native_completion_is_integrated_into_both_existing_auth_paths()
  {
    var root = FindRoot();
    var coordinator = File.ReadAllText(Path.Combine(root, "src", "mobile", "Cozy.User.App", "Features", "Authentication", "AuthRootCoordinator.cs"));
    Assert.Contains("ProfileCompletionCoordinator", coordinator);
    Assert.Contains("RouteAuthenticatedAsync(restoredToken, generation)", coordinator);
    Assert.Contains("RouteAuthenticatedAsync(expectedToken, generation)", coordinator);
    Assert.Contains("ProfileEditorPage", coordinator);
    Assert.Contains("AuthShellRetirement.RemoveFragments", coordinator);
    var path = Path.Combine(root, "src", "mobile", "Cozy.User.App", "Features", "Profile", "ProfileEditorPage.xaml");
    Assert.True(File.Exists(path), "Shared native editor is missing.");
    var xaml = File.ReadAllText(path);
    Assert.Contains("x:DataType=", xaml);
    Assert.Contains("DatePicker", xaml);
    Assert.Contains("ScrollView", xaml);
    Assert.Contains("CozyText", xaml);
    Assert.DoesNotContain("WebView", xaml);
  }

  [Fact]
  public void Targeted_port_and_native_cleanup_share_existing_transport_and_identity_guards()
  {
    var root = FindRoot();
    var di = File.ReadAllText(Path.Combine(root, "src", "mobile", "Cozy.Mobile.Shared", "DependencyInjection.cs"));
    Assert.Contains(".AddHttpClient<CozyApi>", di);
    Assert.Contains("AddTransient<IProfilesApi>", di);
    Assert.Contains("AddTransient<ICozyApi>", di);
    Assert.DoesNotContain("AddHttpClient<IProfilesApi", di);
    var coordinator = File.ReadAllText(Path.Combine(root, "src", "mobile", "Cozy.User.App", "Features", "Authentication", "AuthRootCoordinator.cs"));
    Assert.Contains("ReferenceEquals(sender, _completionPage)", coordinator);
    Assert.Contains("ShowAppShellAsync(args.ExpectedToken, generation)", coordinator);
    Assert.Contains("ProfileCompletionCoordinator.RequiresCompletion(args.Profile)", coordinator);
    Assert.Contains("_profileCompletion.CancelPendingWork()", coordinator);
    Assert.Contains("DetachCompletionPage()", coordinator);
    var page = File.ReadAllText(Path.Combine(root, "src", "mobile", "Cozy.User.App", "Features", "Profile", "ProfileEditorPage.xaml.cs"));
    Assert.Contains("_viewModel.Dispose()", page);
    Assert.Contains("BirthDatePicker.Date = null", page);
    Assert.Contains("_viewModel.Saved -= OnSaved", page);
    Assert.Contains("NameField.Completed -= OnNameCompleted", page);
    Assert.Contains("CancelButton.Clicked -= OnCancelClicked", page);
    var summary = File.ReadAllText(Path.Combine(root, "src", "mobile", "Cozy.User.App", "Features", "Profile", "ProfilePage.xaml"));
    Assert.Contains("{Binding Bio}", summary);
    Assert.Contains("{Binding GenreNames}", summary);
    Assert.DoesNotContain("Text=\"Indie\"", summary);
    Assert.DoesNotContain("Text=\"Jazz\"", summary);
    Assert.DoesNotContain("ImageSource", summary);
  }

  [Fact]
  public void Native_acceptance_supports_real_profile_completion_and_editing()
  {
    var runner = File.ReadAllText(Path.Combine(FindRoot(), "tests", "visual", "native_mobile.py"));
    Assert.Contains("def profile_preferences", runner);
    Assert.Contains("profile-save", runner);
    Assert.Contains("profile-birth-date", runner);
    Assert.Contains("\"profile-preferences\"", runner);
    Assert.Contains("profile.completion.required.birth_date", runner);
  }

  internal static OwnProfileDto Profile(bool preferences = false, bool birthDate = false, long version = 7) =>
    new(Guid.NewGuid(), "Member", "Real bio", new DateOnly(1999, 2, 14), [Guid.NewGuid()], null, [], version, preferences, birthDate);

  private static async Task<T> Invoke<T>(Type port, object api, string method, params object[] args) =>
    await (Task<T>)port.GetMethod(method)!.Invoke(api, args)!;

  internal static string FindRoot()
  {
    var root = new DirectoryInfo(AppContext.BaseDirectory);
    while (root is not null && !File.Exists(Path.Combine(root.FullName, "AGENTS.md"))) root = root.Parent;
    Assert.NotNull(root);
    return root.FullName;
  }

  private sealed class RecordingHandler(object response) : HttpMessageHandler
  {
    public object Response { get; set; } = response;
    public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
    public List<string> Requests { get; } = [];
    public string? Body { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Requests.Add($"{request.Method} {request.RequestUri!.GetComponents(UriComponents.PathAndQuery, UriFormat.UriEscaped).TrimStart('/')}");
      Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
      var envelope = Status == HttpStatusCode.OK
        ? JsonSerializer.Serialize(new { success = true, code = 0, data = Response }, new JsonSerializerOptions(JsonSerializerDefaults.Web))
        : """{"success":false,"code":409,"message":"profiles.error.version.conflict","data":null}""";
      return new(Status) { Content = new StringContent(envelope, Encoding.UTF8, "application/json") };
    }
  }
}
