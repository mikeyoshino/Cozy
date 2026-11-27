namespace Cozy.Contracts.Features.Identity.Authentication;

using System.Net.Mail;
using System.Text;

public enum AuthIdentifierKind { Invalid, Email, Phone }

public static class AuthInputRules
{
  public static AuthIdentifierKind ClassifyIdentifier(string? identifier) =>
    IsEmail(identifier) ? AuthIdentifierKind.Email :
    TryNormalizePhone(identifier, false, out _) ? AuthIdentifierKind.Phone : AuthIdentifierKind.Invalid;

  public static bool IsEmail(string? email)
  {
    var value = email?.Trim();
    return !string.IsNullOrWhiteSpace(value) &&
      CodePointCount(value) <= 320 && CodePointCount(value.ToUpperInvariant()) <= 320 &&
      MailAddress.TryCreate(value, out var address) &&
      string.Equals(address.Address, value, StringComparison.Ordinal);
  }

  public static bool IsNewPassword(string? password)
  {
    if (string.IsNullOrWhiteSpace(password)) return false;
    return CodePointCount(password) is >= 12 and <= 128;
  }

  public static bool TryNormalizePhone(string? phone, bool requireCountryCode, out string normalized)
  {
    normalized = "";
    if (string.IsNullOrWhiteSpace(phone)) return false;
    var builder = new StringBuilder();
    foreach (var character in phone)
    {
      if (char.IsWhiteSpace(character) || character is '-' or '(' or ')') continue;
      if (character is >= '0' and <= '9' || character == '+' && builder.Length == 0)
        builder.Append(character);
      else
        return false;
    }

    var value = builder.ToString();
    var hasPlus = value.StartsWith('+');
    var digits = value.Length - (hasPlus ? 1 : 0);
    if (digits is < 9 or > 15 || requireCountryCode && (!hasPlus || value[1] == '0')) return false;
    normalized = value;
    return true;
  }

  private static int CodePointCount(string value)
  {
    var count = 0;
    foreach (var _ in value.EnumerateRunes()) count++;
    return count;
  }
}
