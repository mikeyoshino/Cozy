namespace Cozy.Api.Features.Parties;

using System.Security.Cryptography;
using Cozy.Application.Features.Parties;
using Microsoft.AspNetCore.DataProtection;

public sealed class PartyCursor(IDataProtectionProvider provider) : IPartyCursor
{
  private readonly IDataProtector _protector = provider.CreateProtector("social.party.pages.v1");
  public string Protect(Guid actor, string scope, Guid after) => _protector.Protect($"{actor:N}|{scope}|{after:N}");
  public Guid? Unprotect(string cursor, Guid actor, string scope)
  {
    if (string.IsNullOrWhiteSpace(cursor) || cursor.Length > 1024) return null;
    try
    {
      var fields = _protector.Unprotect(cursor).Split('|');
      return fields.Length == 3 && fields[0] == actor.ToString("N") && fields[1] == scope &&
        Guid.TryParseExact(fields[2], "N", out var id) && id != Guid.Empty ? id : null;
    }
    catch (CryptographicException) { return null; }
    catch (FormatException) { return null; }
  }
}
