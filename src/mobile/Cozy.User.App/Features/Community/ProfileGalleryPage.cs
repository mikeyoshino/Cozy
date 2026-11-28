namespace Cozy.User.App.Features.Community;

using Cozy.Contracts.Features.Media;
using Cozy.Mobile.Core.Api;
using Cozy.Mobile.Shared;
using Cozy.Mobile.Core.Social;

public sealed class ProfileGalleryPage : SocialPage
{
  private readonly VerticalStackLayout _photos = new() { Spacing = 12 };
  private readonly Button _retry;
  private Guid? _pendingPhoto;
  private Guid[] _ids = [];
  public ProfileGalleryPage()
  {
    _retry = SocialUi.Button(SocialText.Get("social.retry"), () => Run(Retry), canExecute: () => Live);
    _retry.IsVisible = false;
    Content = new ScrollView { Content = new VerticalStackLayout { Padding = 22, Spacing = 16, Children =
      { SocialUi.Button(SocialText.Get("social.back"), async () => await Navigation.PopAsync()), SocialUi.Text(SocialText.Get("social.public_photos"), 24, true),
        SocialUi.Text(SocialText.Get("social.public_rules"), 12),
        _photos, Status, _retry, SocialUi.Button(SocialText.Get("social.add_public"), () => Run(Add), true) } } };
  }
  protected override async void OnAppearing() { base.OnAppearing(); await Run(Refresh); }
  private async Task Refresh()
  {
    var profile = Data(await ServiceHelper.Get<IProfilesApi>().GetOwnProfileAsync(Ct));
    if (profile is null) return;
    _ids = profile.PublicPhotoIds;
    _photos.Children.Clear();
    foreach (var id in _ids)
    {
      var image = new Image { Source = Api.PublicPhotoUri(id), HeightRequest = 150, Aspect = Aspect.AspectFill };
      SemanticProperties.SetDescription(image, SocialText.Format("social.public_photo_number", Array.IndexOf(_ids, id) + 1));
      var actions = SocialUi.Button(SocialText.Get(profile.AvatarMediaId == id ? "social.avatar_options" : "social.photo_options"), () => Run(async () =>
      {
        var action = await SocialUi.Pick(this, SocialText.Get("social.public_photo"), ["set_avatar", "remove"], key => SocialText.Get("social." + key));
        if (action == "set_avatar") Data(await Api.PublishProfilePhotoAsync(id, Array.IndexOf(_ids, id), true, Ct));
        else if (action == "remove") Data(await Api.RemoveProfilePhotoAsync(id, Ct));
        await Refresh();
      }));
      _photos.Children.Add(SocialUi.Card(new VerticalStackLayout { Spacing = 8, Children = { image, actions } }));
    }
  }
  private async Task Add()
  {
    if (_pendingPhoto is not null) { await Retry(); return; }
    if (_ids.Length >= 9) { Status.Text = SocialText.Get("social.public_limit"); return; }
    var photo = await FilePicker.Default.PickAsync(new PickOptions { FileTypes = FilePickerFileType.Images, PickerTitle = SocialText.Get("social.public_photo") });
    if (photo is null || !Live) return;
    if (photo.ContentType is not ("image/jpeg" or "image/png" or "image/webp")) { Status.Text = SocialText.Get("social.photo_types"); return; }
    await using var input = await photo.OpenReadAsync();
    using var memory = new MemoryStream();
    var chunk = new byte[81920];
    int count;
    while ((count = await input.ReadAsync(chunk, Ct)) > 0)
    {
      if (memory.Length + count > 6 * 1024 * 1024) { Status.Text = SocialText.Get("social.public_size"); return; }
      await memory.WriteAsync(chunk.AsMemory(0, count), Ct);
    }
    Status.Text = SocialText.Get("social.uploading_public");
    var upload = Data(await Api.CreateProfilePhotoAsync(new CreateMediaUpload(photo.FileName, photo.ContentType, memory.Length), Guid.NewGuid().ToString("N"), Ct));
    if (upload is null) return;
    memory.Position = 0;
    if (!Data(await Api.UploadProfilePhotoAsync(upload.MediaId, memory, photo.ContentType, Ct))) return;
    _pendingPhoto = upload.MediaId;
    _retry.IsVisible = true;
    var result = await Api.CompleteProfilePhotoAsync(upload.MediaId, Ct);
    await Finish(upload.MediaId, result);
  }
  private async Task Retry()
  {
    if (_pendingPhoto is not { } id) return;
    var status = await Api.ProfilePhotoStatusAsync(id, Ct);
    var details = Data(status);
    if (details is null) return;
    if (details.Retryable)
    {
      if (!Data(await Api.RetryProfilePhotoAsync(id, details.Version, Ct))) return;
      status = await Api.ProfilePhotoStatusAsync(id, Ct);
    }
    else if (details.Status == "Pending")
      status = await Api.CompleteProfilePhotoAsync(id, Ct);
    await Finish(id, status);
  }
  private async Task Finish(Guid id, ApiResult<MediaStatusDetails> result)
  {
    Status.Text = SocialText.Get("social.processing_public");
    for (var attempt = 0; attempt < 90 && result.Data?.Status is "Pending" or "Uploaded" or "Processing"; attempt++)
    {
      await Task.Delay(1000, Ct);
      result = await Api.ProfilePhotoStatusAsync(id, Ct);
    }
    var details = Data(result);
    if (details?.Status != "Ready")
    {
      _retry.IsVisible = details is null || details.Retryable || details.Status is "Pending" or "Uploaded" or "Processing";
      if (details is { Status: "Failed" or "Deleted" or "Expired", Retryable: false }) _pendingPhoto = null;
      Status.Text = SocialText.Get("social.public_processing_failed");
      return;
    }
    var position = _ids.Length;
    var saved = Data(await Api.PublishProfilePhotoAsync(id, position, _ids.Length == 0, Ct));
    if (saved is not null)
    {
      _pendingPhoto = null;
      _retry.IsVisible = false;
      Status.Text = SocialText.Get("social.public_published");
      await Refresh();
    }
  }
  protected override void ClearPrivateState() { _ids = []; _pendingPhoto = null; _retry.IsVisible = false; _photos.Children.Clear(); }
}
