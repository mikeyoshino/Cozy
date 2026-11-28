namespace Cozy.Mobile.Core.Social;

public sealed class SendJournalStorageException(Exception inner)
  : IOException("Secure draft storage is unavailable. Drafts are kept; retry when storage is available.", inner);

public sealed class SendJournalLimitException(string resourceKey) : Exception(resourceKey);
