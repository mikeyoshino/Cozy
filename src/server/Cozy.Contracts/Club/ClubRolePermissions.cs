namespace Cozy.Contracts.Club;

public static class ClubRolePermissions
{
  public static bool HasPermission(string bits, ClubPermission permission)
  {
    int index = (int)permission;
    return Enum.IsDefined(permission) && (uint)index < (uint)bits.Length && bits[index] == '1';
  }

  public static string ApplyChanges(string bits, IReadOnlyDictionary<ClubPermission, bool> changes)
  {
    if (changes.Count == 0)
    {
      return bits;
    }

    if (changes.Keys.Any(key => !Enum.IsDefined(key)))
    {
      throw new ArgumentOutOfRangeException(nameof(changes));
    }

    var length = Math.Max(bits.Length, 1 + changes.Keys.Max(key => (int)key));
    var updated = bits.PadRight(length, '0').ToCharArray();
    foreach (var (permission, enabled) in changes)
    {
      updated[(int)permission] = enabled ? '1' : '0';
    }

    return new string(updated);
  }
}
