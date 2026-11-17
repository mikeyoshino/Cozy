namespace Cozy.Features.Feed.CreatePost;

using Cozy.Platform.Identity;

public sealed class CreatePostHandler(
  IPostStore postStore,
  ICurrentUser currentUser,
  IUnitOfWork unitOfWork)
  : IRequestHandler<CreatePostRequest, Result<CreatePostResponse>>
{
  public async Task<Result<CreatePostResponse>> Handle(
    CreatePostRequest command,
    CancellationToken cancellationToken)
  {
    if (!currentUser.IsAuthenticated)
    {
      return ApiError.From(CommonErrorCode.Unauthorized);
    }

    var visibility = Enum.TryParse<PostVisibility>(command.Visibility, ignoreCase: true, out var parsed)
      ? parsed
      : PostVisibility.Public;

    var post = Post.Publish(
      currentUser.UserId,
      command.Text,
      mediaUrl: command.MediaUrl,
      visibility: visibility);

    postStore.Add(post);
    await unitOfWork.SaveChangesAsync(cancellationToken);

    return new CreatePostResponse(post.Id.Value);
  }
}
