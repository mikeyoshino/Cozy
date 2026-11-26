namespace Cozy.Club.Web.Components.Pages.Audit;

using Cozy.Contracts.Club;

public partial class AuditHistory
{
  private ClubAuditInfo[] Records = [];
  protected override async Task LoadAsync() => Records = await Api.GetAsync<ClubAuditInfo[]>(Venue.Path("audit"));
}
