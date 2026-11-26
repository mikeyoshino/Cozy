namespace Cozy.Club.Web.Components.Layout;

using Microsoft.AspNetCore.Components;

public partial class MainLayout
{
  [Inject] private NavigationManager Navigation { get; set; } = default!;
  private string Path => "/" + Navigation.ToBaseRelativePath(Navigation.Uri).Split('?', '#')[0].Trim('/');
  private StudioGroup ActiveGroup => StudioNavigation.Groups.FirstOrDefault(group => group.Links.Any(link => link.Href == Path)) ?? StudioNavigation.Groups[1];
  private StudioLink ActiveLink => ActiveGroup.Links.FirstOrDefault(link => link.Href == Path) ?? StudioNavigation.Groups[1].Links[0];
}
