# Data model

Extend existing Post aggregate and EF configuration. Use existing User/Venue IDs and repository/unit-of-work conventions. Preserve old text/MediaUrl data during migration.

| Entity | Stored fields / responsibility | Constraints |
|---|---|---|
| Post | Existing AuthorUserId, VenueId, Text, Visibility, MediaUrl, LikeCount plus Status, PublishedAt, Version | Publication intent encoded in status; Version concurrency token |
| PostMedia | PostId, MediaId, SortOrder | Unique post/order; owned exclusive attachment; max four enforced transactionally |
| MediaAsset | Id, OwnerId, Provider, ContentType, ExpectedBytes, Checksum, Status, CreatedAt, ExpiresAt, LeaseUntil, LeaseId, PostId, ErrorCode, Attempts, Version, PurgedAt | Concurrency token; generated keys; size/type/ownership checks |
| MediaVariant | MediaId, Type, Version, Provider, Key, Width, Height, Bytes | Composite media/type/version key and asset FK |
| MediaUploadRequest | OwnerId, Key, RequestHash, MediaId | Unique owner/key; asset FK; session replay |
| FeedRelationship | ActorId, TargetId, Kind, CreatedAt | Unique actor/target/kind; likes, saves, hides, follows, mutes |
| FeedComment | Id, PostId, AuthorId, RootId, Text, CreatedAt, DeletedAt, Version | Same-post root and one reply level enforced by service |
| FeedMention | Id, PostId or CommentId, UserId, Start, Length | Exactly one parent; UTF-16 span and derived handle |
| FeedNotification | Id, RecipientId, ActorId, Kind, PostId, CommentId, ReadAt, CreatedAt, SourceEventId | Unique recipient/kind/source key |
| ContentReport | Id, ReporterId, PostId, Reason, Status, ReviewerId, Resolution, Version, CreatedAt | Unique reporter/post; versioned decisions |
| ModerationAudit | Id, ActorId, Permission, TargetId, Before, After, Reason, Timestamp | Append-only through service; restricted reads |
| MediaOutboxMessage | Id, MediaId, EventType, CreatedAt, PublishedAt, Attempts | Pending publication index; lease/status fencing replaces separate ProcessedMessage table |
| FeedIdempotency | ActorId, Operation, Key, RequestHash, Result | Unique scoped key; changed payload conflicts |

Existing User IDs supply collision-free handles without profile migrations. Indexes support publication, author, comment parent/time, notification recipient/time, report state/time and media lease/expiry queries. Three migrations add media foundation, social/upload persistence and PurgedAt; the first backfills legacy PublishedAt from CreatedAt.

## Transaction boundaries

Post creation binds owned media and writes attachments, publication intent, mentions/notifications and idempotency result in one transaction. Upload completion creates processing outbox rows. Completion writes Uploaded and processing outbox together. Worker writes deterministic immutable files first, then Ready and completion event together; ACK follows commit. Filesystem/SQL partial failure requires reconciliation and orphan cleanup.

Reactions and relationships use desired-state writes with unique constraints. Counts are queries or transactional projections with reconciliation. Comment and mention-notification event commit together. Report and personal hide commit together. Resolution checks expected version and appends audit.

## Migration and retention

Legacy posts need explicit publication/visibility backfill. Existing counts cannot reconstruct user identities; approve historical-count policy before migration. External legacy MediaUrl values require trusted-host/import policy. Preserve old API reads until callers migrate.

Local staging is private. Store provider and generated object keys, not absolute paths or public URLs. Published delivery has a separate access boundary. Removal must revoke delivery even when physical deletion is delayed. Define cache invalidation, evidence retention and account deletion policy before production.

S3 migration keeps provider metadata per asset, verifies checksums during backfill and retains a rollback window. A global DI replacement alone cannot route old local assets correctly.

## Implemented persistence notes

`FeedRelationship` stores post likes, comment likes, saves, hides, follows and mutes with a unique `(ActorId, TargetId, Kind)` key. Counts are computed from these rows; the existing Post.LikeCount is retained as a historical baseline. The implementation uses `FeedComment`, `FeedMention`, `FeedNotification`, `ContentReport`, `ModerationAudit`, `FeedIdempotency` and ordered `PostMedia` tables. Publication/media state remains on the existing Post/MediaAsset aggregates. Social notification rows are the transactional durable delivery record; they are polled, rather than forwarded to an external notification broker.

The migration preserves legacy post text and MediaUrl. Public handles are deterministically derived from User IDs, so no new identity/profile columns or uniqueness migration are required. Profile avatar/bio currently return null. Platform moderation uses persisted UserRole.Admin, separate from Club permissions.

Social mutations serialize through `feed-social`. Publication lifecycle changes additionally acquire `post:{id}` followed by sorted `media:{id}` locks, matching worker completion. User deletion marks attachments Deleted inside the same transaction; worker cleanup purges their files asynchronously. Moderation removal keeps files for review but delivery rechecks the post state. Idempotency records store the request hash and original serialized result; changed payloads conflict.

