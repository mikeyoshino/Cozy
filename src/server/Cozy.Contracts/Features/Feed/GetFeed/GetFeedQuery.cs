namespace Cozy.Contracts.Features.Feed.GetFeed;

public sealed record GetFeedQuery(int Page = 1, int PageSize = 20) : IRequest<Result<GetFeedResponse>>
{
  public const string RouteTemplate = "api/v1/feed";
  public const string RouteName = "feed-get";

  public string Path => $"api/v1/feed?page={Page}&pageSize={PageSize}";
}

public sealed record GetFeedResponse(int Page, int PageSize, IReadOnlyList<FeedPost> Posts);

public sealed record FeedPost(
  Guid Id,
  Guid AuthorUserId,
  Guid? VenueId,
  string Text,
  string? MediaUrl,
  int LikeCount,
  DateTimeOffset CreatedAt);

public sealed class GetFeedValidator : AbstractValidator<GetFeedQuery>
{
  public GetFeedValidator()
  {
    RuleFor(request => request.Page).GreaterThanOrEqualTo(1);
    RuleFor(request => request.PageSize).InclusiveBetween(1, 100);
  }
}
