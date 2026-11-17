namespace Cozy.Features.Feed.CreatePost;

public static class CreatePost
{
  public static class Route
  {
    public const string Pattern = "api/v1/feed/posts";
    public const string Name = "feed.create-post";
  }

  /// <remarks>
  /// Visibility travels as a string because the domain enum must not leak into the contracts
  /// assembly (contracts is the outer boundary and cannot reference the domain).
  /// </remarks>
  public sealed record Command(
    string Text,
    string? MediaUrl,
    string? Visibility = null) : IRequest<Result<Response>>;

  public sealed record Response(Guid PostId);

  public sealed class Validator : AbstractValidator<Command>
  {
    public Validator()
    {
      RuleFor(command => command.Text).MaximumLength(4000);
      RuleFor(command => command.MediaUrl).MaximumLength(1000);
      RuleFor(command => command.Visibility)
        .Must(visibility => visibility is null or "public" or "followers" or "group")
        .WithMessage("visibility must be public, followers or group");
      RuleFor(command => command)
        .Must(command => !string.IsNullOrWhiteSpace(command.Text) || !string.IsNullOrWhiteSpace(command.MediaUrl))
        .WithMessage("a post needs text or media");
    }
  }
}
