namespace Cozy.Application.Feed.CreatePost;

using Cozy.Contracts.Feed.CreatePost;

public sealed class CreatePostHandler(IAppDbContext db, ICurrentUser currentUser)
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

    db.Posts.Add(post);
    await db.SaveChangesAsync(cancellationToken);

    return new CreatePostResponse(post.Id.Value);
  }
}
