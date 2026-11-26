namespace Cozy.Club.Api.Features.Identity;

using System.Text.Json;
using Cozy.Api.Shared.Controllers;
using Cozy.Contracts.Club;
using Cozy.Contracts.Common;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

[ApiController]
[AllowAnonymous]
[EnableRateLimiting("club-onboarding")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ClubOnboardingController(ClubOnboardingService onboarding) : ApiControllerBase
{
  [HttpPost(OnboardingRegistration.Route)]
  [EndpointName("club-onboarding-register")]
  public async Task<IActionResult> Register(OnboardingRegistration input,
    [FromServices] IValidator<OnboardingRegistration> validator, CancellationToken ct)
  {
    var validation = validator.Validate(input);
    return validation.IsValid
      ? ToActionResult(await onboarding.RegisterAsync(input, ct))
      : InvalidFields(validation);
  }

  [HttpPost(OnboardingLogin.Route)]
  [EndpointName("club-onboarding-login")]
  public async Task<IActionResult> Login(OnboardingLogin input,
    [FromServices] IValidator<OnboardingLogin> validator, CancellationToken ct)
  {
    var validation = validator.Validate(input);
    return validation.IsValid
      ? ToActionResult(await onboarding.LoginAsync(input, ct))
      : InvalidFields(validation);
  }

  private BadRequestObjectResult InvalidFields(ValidationResult validation)
  {
    var errors = validation.Errors.GroupBy(error => JsonNamingPolicy.CamelCase.ConvertName(error.PropertyName))
      .ToDictionary(group => group.Key, group => group.Select(error => error.ErrorMessage).ToArray());
    return BadRequest(ApiResponse<object>.Fail(ApiError.From(CommonErrorCode.ValidationFailed), errors));
  }
}
