namespace Cozy.Application.Features.Feed.CreatePost;

using Cozy.Contracts.Features.Feed.CreatePost;

public sealed class CreatePostHandler(
  IRepository<Post> posts,
  IUnitOfWork unitOfWork,
  ICurrentUser currentUser)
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

    posts.Add(post);
    await unitOfWork.SaveChangesAsync(cancellationToken);

    return new CreatePostResponse(post.Id.Value);
  }
}
