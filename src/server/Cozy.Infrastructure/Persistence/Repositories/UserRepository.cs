namespace Cozy.Infrastructure.Persistence.Repositories;

public sealed class UserRepository(CozyDbContext dbContext) : IUserRepository
{
  public Task<User?> FindByPhoneAsync(string phoneNumber, CancellationToken cancellationToken) =>
    dbContext.Users.FirstOrDefaultAsync(user => user.PhoneNumber == phoneNumber, cancellationToken);

  public Task<User?> GetAsync(UserId id, CancellationToken cancellationToken) =>
    dbContext.Users.FirstOrDefaultAsync(user => user.Id == id, cancellationToken);

  public void Add(User user) => dbContext.Users.Add(user);
}
