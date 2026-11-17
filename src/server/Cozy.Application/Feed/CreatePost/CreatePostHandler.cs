namespace Cozy.Application.Feed.CreatePost;

using Cozy.Application.Abstractions;

public sealed class CreatePostHandler(
  IPostRepository postRepository,
  ICurrentUser currentUser,
  IUnitOfWork unitOfWork)
  : IRequestHandler<CreatePostCommand, Result<CreatePostResponse>>
{
  public async Task<Result<CreatePostResponse>> Handle(
    CreatePostCommand command,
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

    postRepository.Add(post);
    await unitOfWork.SaveChangesAsync(cancellationToken);

    return new CreatePostResponse(post.Id.Value);
  }
}
