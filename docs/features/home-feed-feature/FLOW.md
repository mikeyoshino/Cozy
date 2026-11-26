> The customer Feed, Radar, booking screens and startup animation now use native MAUI. The Android emulator run covers the flows listed in the [device verification record](../mobile-native-migration/DEVICE-VERIFICATION.md). iOS and real Stripe settlement still require verification. See the [native architecture](../mobile-native-migration/ARCHITECTURE.md).


# End-to-end flow

Feature IDs refer to [SPEC](SPEC.md), routes to [API](API.md).

F01 Home opens F08 profile, F06 comments or F03 real venue detail (existing VenueNightPage), then venue options and checkout. The Radar navigation button opens the existing Radar tab. Returning retains the feed document and anchor. Booking availability, payment and one-table-per-night rules remain owned by the booking feature.

```mermaid

sequenceDiagram

 participant U as Mobile

 participant A as API

 participant D as PostgreSQL

 participant S as Storage

 participant Q as RabbitMQ

 participant W as Media worker

 U->>A: Create upload session

 A->>D: Pending asset, owner and expiry

 A-->>U: Media ID and upload instructions

 U->>A: PUT content stream

 A->>S: Atomic staging write

 U->>A: Complete upload

 A->>D: Uploaded and processing outbox transaction

 U->>A: Publish with media IDs and idempotency key

 A->>D: Publication intent and PendingMedia

 A-->>U: Owner-only pending card

 D->>Q: Publish outbox with confirms

 Q->>W: Processing requested

 W->>S: Validate, normalize, strip EXIF, encode variants

 W->>D: Ready and completion outbox transaction

 W->>Q: ACK after commit

 W->>D: Reconcile pending post, conditional Published

 U->>A: Poll status or authorized invalidation refresh

 A-->>U: Published card

```

Media transitions through Pending → Uploaded → Processing → Ready. Permanent validation failures become Failed. Transient failures retry with bounded backoff and a processing lease. Abandoned unattached media expires and is cleaned up. Post transitions through PendingMedia → Published or Failed; retry returns to PendingMedia. Published may become owner-Deleted or moderator-Removed. Restore requires authorized review and available media. Text/check-in-only posts can publish immediately.

Upload interruption reuses the session. Completion deduplicates processing requests. Changed content after completion conflicts. Processing that finishes before post creation is reconciled at creation; processing that finishes later triggers publication reconciliation. Lost events are covered by periodic reconciliation. Deletion during processing prevents resurrection.

F05/F07 updates patch one entity and reconcile authoritative counters. F06 retry keeps the same request key. F09 read-all uses a server cutoff so newer notifications remain unread. F10 report plus personal hide commits atomically; moderation changes invalidate content and delivery access.

Pagination binds cursor to viewer, query/mode and ordering boundary. New posts show through refresh/new-items affordance without shifting existing scroll. Realtime messages carry IDs/version hints; access is checked again when retrieving data. Reconnect refetches snapshots.

Failure coverage includes offline draft, expired login, full disk, worker crash, broker outage, duplicate/out-of-order delivery, invalid image, stale moderation version, removed post/comment, denied location and unavailable venue. Each must preserve recoverable user input and expose a localized retry or unavailable state.

## Implemented mobile recovery and concurrency

- Native file selection accepts up to four images, checks the six-MiB source bound while reading, decodes with bounded sampling on Android, applies EXIF orientation, downsizes the longest edge to 1600 pixels, and encodes JPEG at quality 86. A 160-pixel preview is returned only to the local document. Non-Android builds use the MAUI platform image codec to create JPEG; those targets need device verification.

- Each selected image is first written to an account-scoped private local file and journal with a stable upload-session idempotency key. Uploads from a selection run sequentially (one at a time), using session creation, same-origin authenticated streamed PUT, then completion. Identical session/PUT/completion replay supports interruption recovery. Neither image bytes nor API credentials enter the navigation request URL.

- Text, venue, mention spans, media references and the publication idempotency key are persisted as a draft. Atomic temporary-file replacement protects journal writes. Account directories derive from JWT subject; token refresh keeps the same owner directory. Account changes cancel the active native feed request, clear prior search, coordinates, saved mode and rows, then load the new account’s journals.

- An interrupted upload reappears as a recoverable photo in the composer and can retry with its existing local image/session key. Completed uploads can publish while processing; the returned post status is journaled as an owner pending card. Polling is authoritative, every three seconds for at most 60 iterations per active run, and resumes when returning to the feed. Only server-marked transient/retryable failures offer Retry. Every failed pending card offers confirmed deletion with its current version, so permanent invalid media cannot trap a user in a retry loop.

- The draft is cleared only after successful publication acknowledgement and durable pending-state recording. Lost publication responses retain the same draft/key so a retry returns the original post. Local selected-image files are removed once the acknowledged publication has been recorded. Server-owned unattached assets remain subject to server expiry/cleanup.

- Reactions use desired-state requests with immediate UI feedback and failure rollback. Comment retries retain text and key. Notification reads take authoritative unread counts; read-all retains the initial list cutoff across pagination so newer arrivals are left unread.

- The signed-out feed offers the existing account entry point. Offline errors leave the composer usable; an Android force-stop/restart test confirmed the exact text draft survived an offline failed publication.

