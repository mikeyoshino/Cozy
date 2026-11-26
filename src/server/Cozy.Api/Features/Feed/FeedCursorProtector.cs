namespace Cozy.Api.Features.Feed;

using Cozy.Application.Features.Feed;
using Microsoft.AspNetCore.DataProtection;

public sealed class FeedCursorProtector(IDataProtectionProvider provider) : IFeedCursorProtector
{
  private readonly IDataProtector protector = provider.CreateProtector("Cozy.Feed.Cursor.v2");
  public string Protect(string value) => protector.Protect(value);
  public string Unprotect(string value) => protector.Unprotect(value);
}

