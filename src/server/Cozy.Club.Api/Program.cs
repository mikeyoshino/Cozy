using System.Security.Claims;
using Cozy.Api.Shared.Controllers;
using Cozy.Api.Shared.Errors;
using Cozy.Api.Shared.Health;
using Cozy.Api.Shared.Identity;
using Cozy.Application;
using Cozy.Application.Abstractions;
using Cozy.Application.Features.Gigs.CreateGig;
using Cozy.Application.Features.Ticketing.CheckInTicket;
using Cozy.Application.Features.Venues.CreateVenue;
using Cozy.Club.Api.Features.Gigs;
using Cozy.Club.Api.Features.Identity;
using Cozy.Contracts.Common;
using Cozy.Infrastructure;
using Cozy.Observability;
using FluentValidation;
using Cozy.Contracts.Features.Gigs.CreateGig;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole();
builder.AddCozyObservability("cozy-club-api", typeof(Program).Assembly);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddApplication(type => type == typeof(CreateGigHandler)
  || type == typeof(CreateVenueHandler) || type == typeof(CheckInTicketHandler));
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddValidatorsFromAssemblyContaining<CreateGigValidator>();
builder.Services.AddControllers().ConfigureApiBehaviorOptions(options =>
{
  var defaultResponse = options.InvalidModelStateResponseFactory;
  options.InvalidModelStateResponseFactory = context =>
    context.ActionDescriptor is ControllerActionDescriptor action && action.ControllerTypeInfo.AsType() == typeof(ClubOnboardingController)
      ? new BadRequestObjectResult(ApiResponse<object>.Fail(ApiError.From(CommonErrorCode.ValidationFailed)))
      : defaultResponse(context);
});
builder.Services.AddScoped<ClubOnboardingService>();
builder.Services.AddScoped<Cozy.Infrastructure.Features.Venues.FloorPlanService>();
builder.Services.AddSingleton<IPasswordHasher<string>, PasswordHasher<string>>();
builder.Services.AddSingleton<ClubLocalTokens>();
builder.Services.AddSingleton<OnboardingAttempts>();
builder.Services.AddRateLimiter(options =>
{
  options.AddConcurrencyLimiter("club-onboarding", policy => policy.PermitLimit = Math.Clamp(Environment.ProcessorCount, 4, 32));
  options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
  options.OnRejected = (context, ct) => new ValueTask(context.HttpContext.Response.WriteAsJsonAsync(
    ApiResponse<object>.Fail(ApiError.From(CommonErrorCode.TooManyRequests)), ct));
});
builder.Services.AddOpenApi(options => options.AddOperationTransformer<ArtistUploadOperationTransformer>());
builder.Services.AddExceptionHandler<CozyExceptionHandler>();
builder.Services.AddExceptionHandler(options => options.SuppressDiagnosticsCallback = static _ => true);
builder.Services.AddProblemDetails();
PostgresReadinessCheck.Add(builder.Services, () =>
  new Npgsql.NpgsqlConnection(builder.Configuration.GetConnectionString("Cozy")));

var authority = builder.Configuration["ClubAuth:Authority"];
var acceptJwt = builder.Environment.IsDevelopment() || !string.IsNullOrWhiteSpace(authority);
var authentication = builder.Services.AddAuthentication(acceptJwt ? "ClubBearer" : ClubLocalTokens.Scheme)
  .AddBearerToken(ClubLocalTokens.Scheme, options => options.BearerTokenExpiration = TimeSpan.FromHours(1));
if (acceptJwt)
{
  authentication.AddPolicyScheme("ClubBearer", null, options =>
  {
    options.ForwardDefaultSelector = context =>
    {
      var header = context.Request.Headers.Authorization.ToString();
      // Compact JWTs contain periods. Data Protection emits base64url without periods.
      return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) && !header.Contains('.')
        ? ClubLocalTokens.Scheme
        : JwtBearerDefaults.AuthenticationScheme;
    };
  }).AddJwtBearer(options =>
  {
    if (!string.IsNullOrWhiteSpace(authority))
    {
      options.Authority = authority;
      options.Audience = builder.Configuration["ClubAuth:Audience"] ?? "cozy.club";
    }
    // Without an authority, Development uses the project's dotnet user-jwts settings.
  });
}

var storePolicy = new AuthorizationPolicyBuilder()
  .RequireAuthenticatedUser()
  .RequireRole("Store")
  .RequireAssertion(context => Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
    && id != Guid.Empty)
  .Build();
builder.Services.AddAuthorization(options =>
{
  options.DefaultPolicy = storePolicy;
  options.FallbackPolicy = storePolicy;
});

var app = builder.Build();
app.UseExceptionHandler();
app.UseCozyRequestFailureTelemetry(onlyAfterResponseStarted: true);
app.UseStatusCodePages(async context =>
{
  var response = context.HttpContext.Response;
  if (response.StatusCode is StatusCodes.Status401Unauthorized or StatusCodes.Status403Forbidden)
  {
    var code = response.StatusCode == StatusCodes.Status401Unauthorized ? CommonErrorCode.Unauthorized : CommonErrorCode.Forbidden;
    await response.WriteAsJsonAsync(ApiResponse<object>.Fail(ApiError.From(code)));
  }
});
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers().RequireAuthorization();
app.MapArtistMedia();
app.MapCozyHealth();
if (app.Environment.IsDevelopment())
{
  app.MapOpenApi().AllowAnonymous();
}

app.Run();
