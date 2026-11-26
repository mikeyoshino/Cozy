namespace Cozy.Mobile.Core.Api;

using Cozy.Contracts.Features.Media;

public partial interface ICozyApi
{

  Task<ApiResult<MediaUploadSession>> CreateMediaUploadAsync(CreateMediaUpload input, string key, CancellationToken ct = default);

  Task<ApiResult<bool>> UploadFeedMediaAsync(Guid id, StreamContent content, CancellationToken ct = default);

  Task<ApiResult<MediaStatusDetails>> CompleteFeedMediaAsync(Guid id, CancellationToken ct = default);

  Task<ApiResult<MediaStatusDetails>> GetFeedMediaStatusAsync(Guid id, CancellationToken ct = default);

  Task<ApiResult<bool>> DeleteFeedMediaAsync(Guid id, CancellationToken ct = default);

  Task PrefetchFeedImageAsync(string path, CancellationToken ct = default);

  Task<Stream> OpenFeedImageAsync(string relativePath, CancellationToken ct = default);
}
