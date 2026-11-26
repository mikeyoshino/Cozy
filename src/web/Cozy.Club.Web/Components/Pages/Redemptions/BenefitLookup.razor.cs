namespace Cozy.Club.Web.Components.Pages.Redemptions;

using Cozy.Contracts.Club;
using Cozy.Contracts.Features.Promotions;

public partial class BenefitLookup
{
  private string Code = "";
  private BenefitInfo? Info;
  private bool CanVerify => Venue.Has(ClubPermission.BenefitsVerify);
  private bool CanRedeem => Venue.Has(ClubPermission.BenefitsRedeem);
  private bool InWindow => Info is not null && DateTimeOffset.UtcNow >= Info.UseFrom && DateTimeOffset.UtcNow < Info.UseUntil;
  private string Time(DateTimeOffset time) => Venue.Local(time).ToString("dd/MM/yyyy HH:mm:ss");
  private void ClearLookup() => Info = null;

  private DateOnly Night;

  protected override async Task LoadAsync()
  {
    if (Night == default)
    {
      Night = DateOnly.FromDateTime(Venue.Local(DateTimeOffset.UtcNow).AddHours(-4));
    }
    if (CanVerify && !string.IsNullOrWhiteSpace(Code))
    {
      await VerifyAsync();
    }
  }

  private Task SubmitAsync() => CanVerify ? RunAsync(VerifyAsync) : RedeemAsync();

  private async Task VerifyAsync()
  {
    var code = Code.Trim();
    Info = null;
    var selectedDate = Night;
    var info = await Api.SendAsync<BenefitInfo>(HttpMethod.Post, Venue.Path("redemptions/verify"), new BenefitCode(code, selectedDate));
    if (Code.Trim() == code && Night == selectedDate)
    {
      Info = info;
    }
  }

  private Task RedeemAsync() => RunAsync(async () =>
  {
    var code = new BenefitCode(Info?.Code ?? Code.Trim(), Night);
    try
    {
      var result = await Api.SendAsync<BenefitInfo>(HttpMethod.Post, Venue.Path("redemptions"), code);
      if (Code.Trim() == code.Code)
      {
        Info = result;
      }
    }
    catch (ClubApiException ex) when (CanVerify && ex.StatusCode == System.Net.HttpStatusCode.Conflict)
    {
      await VerifyAsync();
      throw;
    }
  });
}
