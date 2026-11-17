namespace Cozy.Contracts.Features.Feed.CreatePost;

/// <remarks>Visibility travels as a string so the domain enum does not leak into contracts.</remarks>
public sealed record CreatePostCommand(string Text, string? MediaUrl, string? Visibility = null)
  : IRequest<Result<CreatePostResponse>>
{
  public const string RouteTemplate = "api/v1/feed/posts";
  public const string RouteName = "feed-create-post";

  public string Path => RouteTemplate;
}

public sealed record CreatePostResponse(Guid PostId);

public sealed class CreatePostValidator : AbstractValidator<CreatePostCommand>
{
  public CreatePostValidator()
  {
    RuleFor(request => request.Text).MaximumLength(4000);
    RuleFor(request => request.MediaUrl).MaximumLength(1000);
    RuleFor(request => request.Visibility)
      .Must(visibility => visibility is null or "public" or "followers" or "group")
      .WithMessage("visibility must be public, followers or group");
    RuleFor(request => request)
      .Must(request => !string.IsNullOrWhiteSpace(request.Text) || !string.IsNullOrWhiteSpace(request.MediaUrl))
      .WithMessage("a post needs text or media");
  }
}
