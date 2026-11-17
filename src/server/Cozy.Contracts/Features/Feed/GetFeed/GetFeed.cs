namespace Cozy.Features.Feed.GetFeed;

public static class GetFeed
{
  public static class Route
  {
    public const string Pattern = "api/v1/feed";
    public const string Name = "feed.get";
  }

  public sealed record Query(int Page = 1, int PageSize = 20) : IRequest<Result<Response>>;

  public sealed record Response(int Page, int PageSize, IReadOnlyList<PostDto> Posts);

  public sealed record PostDto(
    Guid Id,
    Guid AuthorUserId,
    Guid? VenueId,
    string Text,
    string? MediaUrl,
    int LikeCount,
    DateTimeOffset CreatedAt);

  public sealed class Validator : AbstractValidator<Query>
  {
    public Validator()
    {
      RuleFor(query => query.Page).GreaterThanOrEqualTo(1);
      RuleFor(query => query.PageSize).InclusiveBetween(1, 100);
    }
  }
}
