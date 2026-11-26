namespace Cozy.Application.Features.Feed;

using System.Linq.Expressions;

public interface IFeedPostPaging
{
  IQueryable<Post> Before(IQueryable<Post> query, DateTimeOffset timestamp, Guid id);
  IQueryable<T> Before<T, TKey>(IQueryable<T> query, Expression<Func<T, DateTimeOffset>> timestamp,
    Expression<Func<T, TKey>> key, DateTimeOffset beforeTimestamp, TKey beforeKey);
}
