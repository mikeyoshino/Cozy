namespace Cozy.Infrastructure.Features.Feed;

using Cozy.Application.Features.Feed;
using System.Linq.Expressions;

public sealed class FeedPostPaging : IFeedPostPaging
{
  public IQueryable<Post> Before(IQueryable<Post> query, DateTimeOffset timestamp, Guid id) =>
    Before(query, post => post.PublishedAt ?? post.CreatedAt, post => post.Id, timestamp, new PostId(id));

  public IQueryable<T> Before<T, TKey>(IQueryable<T> query, Expression<Func<T, DateTimeOffset>> timestamp,
    Expression<Func<T, TKey>> key, DateTimeOffset beforeTimestamp, TKey beforeKey)
  {
    Expression<Func<DateTimeOffset, TKey, bool>> comparison = (time, id) => EF.Functions.LessThan(
      ValueTuple.Create(time, id), ValueTuple.Create(beforeTimestamp, beforeKey));
    var parameter = Expression.Parameter(typeof(T), "row");
    var timeBody = new Substitute(timestamp.Parameters[0], parameter).Visit(timestamp.Body)!;
    var keyBody = new Substitute(key.Parameters[0], parameter).Visit(key.Body)!;
    var body = new Substitute(comparison.Parameters[0], timeBody).Visit(comparison.Body)!;
    body = new Substitute(comparison.Parameters[1], keyBody).Visit(body)!;
    return query.Where(Expression.Lambda<Func<T, bool>>(body, parameter));
  }

  private sealed class Substitute(ParameterExpression parameter, Expression replacement) : ExpressionVisitor
  {
    protected override Expression VisitParameter(ParameterExpression node) => node == parameter ? replacement : base.VisitParameter(node);
  }
}
