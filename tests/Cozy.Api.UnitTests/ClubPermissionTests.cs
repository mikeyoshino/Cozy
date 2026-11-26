namespace Cozy.Api.UnitTests;

using Cozy.Contracts.Club;
using Xunit;

public sealed class ClubPermissionTests
{
  [Fact]
  public void Publishing_is_index_two_and_old_roles_deny_new_permissions()
  {
    Assert.Equal(2, (int)ClubPermission.SchedulePublish);
    Assert.False(ClubRolePermissions.HasPermission("110100", ClubPermission.SchedulePublish));
    Assert.True(ClubRolePermissions.HasPermission("111100", ClubPermission.SchedulePublish));
    Assert.False(ClubRolePermissions.HasPermission("111100", ClubPermission.ReportsView));
    Assert.False(ClubRolePermissions.HasPermission("111100", (ClubPermission)99));
  }

  [Fact]
  public void Editing_a_known_bit_preserves_unknown_bits_and_pads_older_roles()
  {
    Assert.Equal("1111000000000001", ClubRolePermissions.ApplyChanges("1101000000000001",
      new Dictionary<ClubPermission, bool> { [ClubPermission.SchedulePublish] = true }));
    Assert.Equal("100001", ClubRolePermissions.ApplyChanges("1",
      new Dictionary<ClubPermission, bool> { [ClubPermission.StaffManage] = true }));
  }
}
