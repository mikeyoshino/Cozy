namespace Cozy.Club.Web.Components.Pages.Staff;

using Cozy.Contracts.Club;
using Microsoft.AspNetCore.Components;
using static Cozy.Contracts.Club.ClubPermission;

public partial class StaffEditor
{
  private static readonly (string Title, (ClubPermission Permission, string Label)[] Entries)[] PermissionGroups =
  [
    ("งานและศิลปิน", [(ScheduleView, "ดูตาราง"), (StagesManage, "จัดการเวที"),
      (SchedulePublish, "เพิ่มและแก้ไขการแสดง"), (ScheduleCancel, "ยกเลิกการแสดง"), (ArtistsManage, "จัดการศิลปิน")]),
    ("โปรโมชั่นและโต๊ะ", [(PromotionsManage, "จัดการโปรโมชั่น"), (FlashDealsView, "ดูดีล"),
      (FlashDealsActivate, "เปิดดีล"), (FlashDealsStop, "พักหรือสิ้นสุดดีล"), (InventoryManage, "จัดการโต๊ะและรอบขาย")]),
    ("ร้านและทีมงาน", [(BenefitsVerify, "ตรวจสิทธิ์ลูกค้า"), (BenefitsRedeem, "ยืนยันใช้สิทธิ์"),
      (ReportsView, "ดูรายงาน"), (AuditView, "ดูประวัติ"), (StaffManage, "จัดการทีม")])
  ];

  private static readonly ClubPermission[] BookingPermissions = [BookingSettingsManage, BookingsView, BookingsCheckIn, PaymentsReconcile];
  private ClubTeam? Team;
  private ClubRoleInfo? SelectedRole;
  private Dictionary<ClubPermission, bool> Changes = [];
  private string RoleName = "";
  private Guid? CopyId;
  private ClubMemberInfo? EditingMember;
  private string MemberId = "";
  private Guid MemberRole;
  private bool MemberActive = true;

  protected override async Task LoadAsync()
  {
    Team = await Api.GetAsync<ClubTeam>(Venue.Path("staff"));
    SelectedRole = Team.Roles.FirstOrDefault(r => r.Id == SelectedRole?.Id) ?? Team.Roles.FirstOrDefault();
    Changes.Clear();
    ResetMember();
  }

  private void SelectRole(ChangeEventArgs change)
  {
    SelectedRole = Team!.Roles.FirstOrDefault(r => r.Id.ToString() == change.Value?.ToString());
    Changes.Clear();
  }

  private bool IsOwnerManagement(ClubPermission p) => p == StaffManage
    && Team!.Members.Any(m => m.UserId == Team.OwnerId && m.RoleId == SelectedRole?.Id);

  private bool IsChecked(ClubPermission p) => Changes.TryGetValue(p, out bool value)
    ? value : ClubRolePermissions.HasPermission(SelectedRole!.Permission, p);

  private void Toggle(ClubPermission p, bool value)
  {
    if (ClubRolePermissions.HasPermission(SelectedRole!.Permission, p) == value)
    {
      Changes.Remove(p);
    }
    else
    {
      Changes[p] = value;
    }
  }

  private Task SavePermissionsAsync() => RunAsync(async () =>
  {
    var role = SelectedRole!;
    await Api.SendAsync<ClubRoleInfo>(HttpMethod.Patch, Venue.Path($"roles/{role.Id}"),
      new EditClubRole(role.Version, Changes));
    await LoadAsync();
  }, "บันทึกสิทธิ์ของบทบาทแล้ว");

  private Task CreateRoleAsync() => RunAsync(async () =>
  {
    SelectedRole = await Api.SendAsync<ClubRoleInfo>(HttpMethod.Post, Venue.Path("roles"),
      new CreateClubRole(RoleName.Trim(), CopyId));
    RoleName = "";
    CopyId = null;
    await LoadAsync();
  }, "สร้างบทบาทแล้ว");

  private string RoleNameFor(Guid id) => Team!.Roles.FirstOrDefault(r => r.Id == id)?.Name ?? id.ToString();

  private void EditMember(ClubMemberInfo member)
  {
    EditingMember = member;
    MemberId = member.UserId.ToString();
    MemberRole = member.RoleId;
    MemberActive = member.IsActive;
  }

  private void ResetMember()
  {
    EditingMember = null;
    MemberId = "";
    MemberRole = Team!.Roles.FirstOrDefault()?.Id ?? Guid.Empty;
    MemberActive = true;
  }

  private Task SaveMemberAsync() => RunAsync(async () =>
  {
    if (!Guid.TryParse(MemberId, out var id) || id == Guid.Empty)
    {
      throw new ArgumentException("กรอกรหัสบัญชีพนักงานในรูป UUID");
    }

    if (id == Team!.OwnerId)
    {
      throw new ArgumentException("บัญชีเจ้าของร้านได้รับการคุ้มครอง");
    }

    await Api.SendAsync<ClubMemberInfo>(HttpMethod.Put, Venue.Path($"members/{id}"),
      new SetClubMember(MemberRole, MemberActive, EditingMember?.Version ?? 0));
    await LoadAsync();
  }, "บันทึกสมาชิกแล้ว");
}
