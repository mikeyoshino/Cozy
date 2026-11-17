namespace Cozy.Server.UnitTests;

using Cozy.Features.Feed.CreatePost;
using Cozy.Features.Identity.VerifyOtp;
using Cozy.Features.Radar.SearchRadar;
using Cozy.Features.Venues.CreateVenue;
using FluentValidation.TestHelper;
using Xunit;

public sealed class ValidatorTests
{
  [Fact]
  public void Create_venue_requires_a_location_inside_the_globe()
  {
    var validator = new CreateVenue.Validator();

    var result = validator.TestValidate(
      new CreateVenue.Command("Prow", "Ratchada", 120, 100.5, [Guid.NewGuid()]));

    result.ShouldHaveValidationErrorFor(command => command.Latitude);
  }

  [Fact]
  public void Create_venue_requires_at_least_one_genre()
  {
    var validator = new CreateVenue.Validator();

    var result = validator.TestValidate(
      new CreateVenue.Command("Prow", "Ratchada", 13.7, 100.5, []));

    result.ShouldHaveValidationErrorFor(command => command.GenreIds);
  }

  [Fact]
  public void Radar_rejects_a_radius_wider_than_the_city()
  {
    var validator = new SearchRadar.Validator();

    var result = validator.TestValidate(
      new SearchRadar.Query(13.7, 100.5, 500, null));

    result.ShouldHaveValidationErrorFor(query => query.RadiusKm);
  }

  [Fact]
  public void OTP_requires_a_thai_style_phone_number_and_six_digits()
  {
    var validator = new VerifyOtp.Validator();

    var result = validator.TestValidate(new VerifyOtp.Command("abc", "12", null));

    result.ShouldHaveValidationErrorFor(command => command.PhoneNumber);
    result.ShouldHaveValidationErrorFor(command => command.OtpCode);
  }

  [Fact]
  public void A_post_needs_text_or_media()
  {
    var validator = new CreatePost.Validator();

    var result = validator.TestValidate(new CreatePost.Command("", null));

    Assert.False(result.IsValid);
  }
}

