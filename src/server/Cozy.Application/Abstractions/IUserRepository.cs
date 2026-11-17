namespace Cozy.Application.Abstractions;

public interface IUserRepository
{
  Task<User?> FindByPhoneAsync(string phoneNumber, CancellationToken cancellationToken);

  Task<User?> GetAsync(UserId id, CancellationToken cancellationToken);

  void Add(User user);
}
