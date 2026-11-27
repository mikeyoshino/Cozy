using System.Text;
using Cozy.Api.Features.Bookings;
using Cozy.Api.Features.Identity;
using Cozy.Api.Features.Realtime;
using Cozy.Contracts.Features.Venues;
using Cozy.Api.Shared.Controllers;
using Cozy.Api.Shared.Errors;
using Cozy.Api.Shared.Health;
using Cozy.Api.Shared.Identity;
using Cozy.Api.Identity;
using Cozy.Application;
using Cozy.Application.Abstractions;
using Cozy.Infrastructure;
using Cozy.Infrastructure.Features.Promotions;
using Cozy.Infrastructure.Persistence;
using Cozy.Observability;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

// Windows Event Log provider throws when the account cannot write to it, which would turn a
// logging call into a failed request. Console is enough for the API and works everywhere.
builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole(options => options.SingleLine = true);
builder.AddCozyObservability("cozy-api", typeof(Program).Assembly);

builder.Services.AddHttpContextAccessor();
builder.Services.AddDataProtection();
builder.Services.AddScoped<Cozy.Application.Features.Feed.FeedService>();
builder.Services.AddScoped<Cozy.Application.Features.Feed.IFeedPostPaging, Cozy.Infrastructure.Features.Feed.FeedPostPaging>();
builder.Services.AddScoped<Cozy.Application.Features.Feed.IFeedCursorProtector, Cozy.Api.Features.Feed.FeedCursorProtector>();
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddAuthenticationInfrastructure();
builder.Services.AddSingleton<IOtpDelivery>(Cozy.Infrastructure.Features.Identity.OtpDeliverySelection.Create(
  builder.Environment.EnvironmentName, builder.Configuration["Authentication:Otp:Provider"]));
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddSingleton<ITokenService, TokenService>();
builder.Services.AddScoped<PlatformAdminLogin>();
var bookingProvider = builder.Configuration["BookingPayments:Provider"];
if (string.Equals(bookingProvider, "Stripe", StringComparison.OrdinalIgnoreCase))
{
  builder.Services.AddHttpClient<IBookingPaymentProvider, StripeBookingPaymentProvider>();
}
else if (builder.Environment.IsDevelopment() && (string.IsNullOrWhiteSpace(bookingProvider) ||
  string.Equals(bookingProvider, "Development", StringComparison.OrdinalIgnoreCase)))
{
  builder.Services.AddScoped<IBookingPaymentProvider, DevelopmentBookingPaymentProvider>();
}
else
{
  builder.Services.AddScoped<IBookingPaymentProvider, UnconfiguredBookingPaymentProvider>();
}

builder.Services.AddHostedService<Cozy.Api.Features.Bookings.BookingExpiryWorker>();
builder.Services.AddControllers();
builder.Services.AddSignalR();
builder.Services.AddHostedService<VenueChangeListener>();
builder.Services.AddExceptionHandler<CozyExceptionHandler>();
builder.Services.AddExceptionHandler(options => options.SuppressDiagnosticsCallback = static _ => true);
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
PostgresReadinessCheck.Add(builder.Services, () =>
  new Npgsql.NpgsqlConnection(builder.Configuration.GetConnectionString("Cozy")));

var jwtKey = builder.Configuration["Jwt:Key"]
  ?? throw new InvalidOperationException("Jwt:Key is not configured");

builder.Services
  .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
  .AddJwtBearer(options =>
  {
    options.TokenValidationParameters = new TokenValidationParameters
    {
      ValidateIssuer = true,
      ValidIssuer = builder.Configuration["Jwt:Issuer"],
      ValidateAudience = true,
      ValidAudience = builder.Configuration["Jwt:Audience"],
      ValidateIssuerSigningKey = true,
      IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
      ValidateLifetime = true,
      ClockSkew = TimeSpan.FromSeconds(30)
    };

    // The auth middleware short-circuits, so 401/403 must write the envelope themselves.
    options.Events = new JwtBearerEvents
    {
      OnChallenge = async context =>
      {
        context.HandleResponse();
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        await context.Response.WriteAsJsonAsync(ApiResponse<object>.Fail(ApiError.From(CommonErrorCode.Unauthorized)));
      },
      OnForbidden = async context =>
      {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        await context.Response.WriteAsJsonAsync(ApiResponse<object>.Fail(ApiError.From(CommonErrorCode.Forbidden)));
      }
    };
  });

builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(options => options.AddPolicy("platform-admin-login", context =>
  System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
    _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions
    {
      PermitLimit = 5, Window = TimeSpan.FromMinutes(1), QueueLimit = 0
    })));
builder.Services.AddBookingWriteLimit();
builder.Services.AddCustomerAuthLimit();

var app = builder.Build();

app.UseExceptionHandler();
app.UseCozyRequestFailureTelemetry(onlyAfterResponseStarted: true);
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

if (app.Environment.IsDevelopment())
{
  app.MapOpenApi();
  await app.Services.EnsureDatabaseAndSeedAsync();
}

app.MapControllers();
app.MapHub<VenueHub>(VenueUpdateEvents.Route);
app.MapArtistMedia();
app.MapCozyHealth();

await app.RunAsync();
