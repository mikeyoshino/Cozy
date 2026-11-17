namespace Cozy.Features.Identity;

public sealed class UserStore(CozyDbContext dbContext) : IUserStore
{
  public Task<User?> FindByPhoneAsync(string phoneNumber, CancellationToken cancellationToken) =>
    dbContext.Users.FirstOrDefaultAsync(user => user.PhoneNumber == phoneNumber, cancellationToken);

  public Task<User?> GetAsync(UserId id, CancellationToken cancellationToken) =>
    dbContext.Users.FirstOrDefaultAsync(user => user.Id == id, cancellationToken);

  public void Add(User user) => dbContext.Users.Add(user);
}
