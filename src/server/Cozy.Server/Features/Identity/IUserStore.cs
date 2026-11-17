namespace Cozy.Features.Identity;

public interface IUserStore
{
  Task<User?> FindByPhoneAsync(string phoneNumber, CancellationToken cancellationToken);

  Task<User?> GetAsync(UserId id, CancellationToken cancellationToken);

  void Add(User user);
}
