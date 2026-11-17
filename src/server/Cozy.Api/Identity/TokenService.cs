namespace Cozy.Api.Identity;

using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Cozy.Application.Abstractions;
using Microsoft.IdentityModel.Tokens;

public sealed class TokenService(IConfiguration configuration) : ITokenService
{
  public string CreateAccessToken(User user)
  {
    var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(configuration["Jwt:Key"]!));

    var claims = new[]
    {
      new Claim(ClaimTypes.NameIdentifier, user.Id.Value.ToString()),
      new Claim(ClaimTypes.Role, user.Role.ToString()),
      new Claim("phone", user.PhoneNumber)
    };

    var token = new JwtSecurityToken(
      issuer: configuration["Jwt:Issuer"],
      audience: configuration["Jwt:Audience"],
      claims: claims,
      expires: DateTime.UtcNow.AddMinutes(30),
      signingCredentials: new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256));

    return new JwtSecurityTokenHandler().WriteToken(token);
  }

  public string CreateRefreshToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
}
