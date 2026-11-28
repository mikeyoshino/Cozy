namespace Cozy.Domain.Features.Chat;

using Cozy.Domain.Common;
using Cozy.Domain.Features.Identity;

public sealed class UserBlock
{
  private UserBlock() { }

  public UserId BlockerId { get; private set; }
  public UserId BlockedId { get; private set; }

  public static UserBlock Create(UserId blockerId, UserId blockedId)
  {
    if (blockerId.Value == Guid.Empty || blockedId.Value == Guid.Empty || blockerId == blockedId)
      throw new DomainException("user_block_invalid", "A block requires two different users.");
    return new UserBlock { BlockerId = blockerId, BlockedId = blockedId };
  }
}
