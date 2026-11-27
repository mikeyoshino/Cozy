using Cozy.Club.Web;
using Cozy.Club.Web.Components;
using Cozy.Observability;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Localization;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole();
builder.AddCozyObservability("cozy-club-web", typeof(Program).Assembly);
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddLocalization(options => options.ResourcesPath = "Resources");
builder.Services.Configure<RequestLocalizationOptions>(options =>
{
  string[] cultures = ["th-TH", "th", "en-US", "en"];
  options.SetDefaultCulture("th-TH").AddSupportedCultures(cultures).AddSupportedUICultures(cultures);
  options.RequestCultureProviders = [new QueryStringRequestCultureProvider(), new CookieRequestCultureProvider()];
});
builder.AddClubSignIn();
builder.AddPlatformAdmin();
builder.Services.AddCascadingAuthenticationState();
void ConfigureClubApi(HttpClient http)
{
  var address = builder.Configuration["ClubApi:BaseUrl"]
    ?? throw new InvalidOperationException("Configure ClubApi:BaseUrl.");
  http.BaseAddress = new Uri(address, UriKind.Absolute);
}
builder.Services.AddHttpClient<ClubApiClient>(ConfigureClubApi);
builder.Services.AddHttpClient<ClubOnboardingClient>(ConfigureClubApi);
builder.Services.AddHttpClient("ArtistMedia", ConfigureClubApi);
builder.Services.AddHttpClient(ClubApiReadinessCheck.Client, ConfigureClubApi)
  .ConfigurePrimaryHttpMessageHandler(static () => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddHealthChecks().AddCheck<ClubApiReadinessCheck>("club-api",
  tags: [CozyHealth.ReadinessTag], timeout: TimeSpan.FromSeconds(4));

var app = builder.Build();
if (!app.Environment.IsDevelopment())
{
  app.UseExceptionHandler(new ExceptionHandlerOptions
  {
    ExceptionHandlingPath = "/Error",
    CreateScopeForErrors = true,
    SuppressDiagnosticsCallback = static _ => true
  });
  app.UseHsts();
}

app.UseCozyRequestFailureTelemetry(onlyAfterResponseStarted: false);
app.UseWhen(context => !context.Request.Path.StartsWithSegments("/health"), branch => branch.UseHttpsRedirection());
app.UseRequestLocalization();
app.Use(async (context, next) =>
{
  // The subsequent Blazor connection does not include the page's culture query string.
  if (context.Features.Get<IRequestCultureFeature>() is { Provider: QueryStringRequestCultureProvider } culture)
  {
    context.Response.Cookies.Append(CookieRequestCultureProvider.DefaultCookieName,
      CookieRequestCultureProvider.MakeCookieValue(culture.RequestCulture),
      new CookieOptions { Path = "/", HttpOnly = true, IsEssential = true, SameSite = SameSiteMode.Lax, Secure = context.Request.IsHttps });
  }
  await next();
});
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();
app.MapArtistMedia();
app.MapClubRegistration();
app.MapPlatformAdmin();
if (!string.IsNullOrWhiteSpace(builder.Configuration["ClubAuth:Authority"]))
{
  app.MapGet("/account/login", (string? returnUrl) => Results.Challenge(
    new AuthenticationProperties
    {
      RedirectUri = Microsoft.AspNetCore.Http.HttpResults.RedirectHttpResult.IsLocalUrl(returnUrl) ? returnUrl : ClubSignIn.StudioHome
    }, [OpenIdConnectDefaults.AuthenticationScheme]));
}
app.MapPost("/account/logout", async (HttpContext context, IAntiforgery antiforgery) =>
{
  await antiforgery.ValidateRequestAsync(context);
  await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
  return Results.LocalRedirect("/");
}).RequireAuthorization();
app.MapStaticAssets();
app.MapCozyHealth();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
app.Run();
