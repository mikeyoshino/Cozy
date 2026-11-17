using System.Text;
using Cozy.Api.Errors;
using Cozy.Api.Identity;
using Cozy.Application;
using Cozy.Application.Abstractions;
using Cozy.Domain.Features.Identity;
using Cozy.Infrastructure;
using Cozy.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

// Windows Event Log provider throws when the account cannot write to it, which would turn a
// logging call into a failed request. Console is enough for the API and works everywhere.
builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole(options => options.SingleLine = true);

builder.Services.AddHttpContextAccessor();
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddSingleton<ITokenService, TokenService>();
builder.Services.AddControllers();
builder.Services.AddExceptionHandler<CozyExceptionHandler>();
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();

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

builder.Services.AddAuthorizationBuilder()
  .AddPolicy("StoreOnly", policy => policy.RequireRole(nameof(UserRole.Store)));

var app = builder.Build();

app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
  app.MapOpenApi();
  await app.Services.EnsureDatabaseAndSeedAsync();
}

app.MapControllers();
app.MapHealthChecks("/health/live");
app.MapHealthChecks("/health/ready");

await app.RunAsync();
