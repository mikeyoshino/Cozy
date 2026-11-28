namespace Cozy.Api.Features.Profiles;

using System.Globalization;
using System.Security.Cryptography;
using Cozy.Application.Features.Profiles;
using Microsoft.AspNetCore.DataProtection;

public sealed class ProfileDiscoveryCursor(IDataProtectionProvider provider) : IProfileDiscoveryCursor
{
  private readonly IDataProtector _protector = provider.CreateProtector("social.discovery.v1");

  public string Protect(Guid actor, long preferenceVersion, DiscoveryKey key)
  {
    if (actor == Guid.Empty || preferenceVersion < 0 || key.SharedCount <= 0 || key.UserId == Guid.Empty)
      throw new ArgumentException("A discovery cursor requires a valid owner, version and ranking key.");
    return _protector.Protect(string.Create(CultureInfo.InvariantCulture,
      $"{actor:N}|{preferenceVersion}|{key.SharedCount}|{key.UserId:N}"));
  }

  public DiscoveryKey? Unprotect(string cursor, Guid actor, long preferenceVersion)
  {
    if (string.IsNullOrWhiteSpace(cursor) || cursor.Length > 1024)
      return null;

    string payload;
    try
    {
      payload = _protector.Unprotect(cursor);
    }
    catch (CryptographicException)
    {
      return null;
    }
    catch (FormatException)
    {
      return null;
    }

    var fields = payload.Split('|');
    if (fields.Length != 4 ||
        !Guid.TryParseExact(fields[0], "N", out var owner) || owner == Guid.Empty || owner != actor ||
        !long.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out var version) ||
        version < 0 || version != preferenceVersion ||
        !int.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out var count) || count <= 0 ||
        !Guid.TryParseExact(fields[3], "N", out var userId) || userId == Guid.Empty)
      return null;
    return new DiscoveryKey(count, userId);
  }
}
