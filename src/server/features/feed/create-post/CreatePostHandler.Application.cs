namespace Cozy.Features.Feed.CreatePost;

using Cozy.Platform.Identity;

public sealed class CreatePostHandler(
  IPostStore postStore,
  ICurrentUser currentUser,
  IUnitOfWork unitOfWork)
  : IRequestHandler<CreatePost.Command, Result<CreatePost.Response>>
{
  public async Task<Result<CreatePost.Response>> Handle(
    CreatePost.Command command,
    CancellationToken cancellationToken)
  {
    if (!currentUser.IsAuthenticated)
    {
      return ApiProblem.Unauthorized("sign-in required");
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

    return new CreatePost.Response(post.Id.Value);
  }
}
