namespace Cozy.Application.Abstractions;

public enum PasswordCheck { Failed, Success, NeedsRehash }

public interface IUserPasswordHasher
{
  string DummyHash { get; }
  string Hash(string password);
  PasswordCheck Verify(string encodedHash, string password);
}
