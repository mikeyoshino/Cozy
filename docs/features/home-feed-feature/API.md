# API contracts

Implemented contracts, verified locally on 2026-11-25. Existing v1 feed contracts remain available during caller migration. Use existing Result/ApiError conventions, authenticated caller identity, DTO mapping methods and brace-based controllers. New customer routes use `/api/v2`; the version separates cursor and multi-image semantics from existing v1 consumers.

## Customer endpoints

| Feature | Method and path under /api/v2 | Request | Response |
|---|---|---|---|
| F01/F11 | GET /feed | cursor?, limit=20, mode=all/following/nearby, q?, latitude?, longitude?, radiusKm? | FeedPage |
| F01 | GET /feed/posts/{id} | — | PostDetails, access checked |
| F02 | POST /feed/posts | text, venueId?, mediaIds[], mentions[] | 201 Published or 202 PendingMedia, postId/status |
| F02 | GET /feed/posts/{id}/status | Owner only | status, failedMediaIds, retryable |
| F02 | POST /feed/posts/{id}/retry | Owner, expectedVersion | 202 authoritative status |
| F07 | DELETE /feed/posts/{id} | Owner, expectedVersion | 204 |
| F02 | POST /media/uploads | fileName, contentType, bytes | 201 UploadSession |
| F02 | PUT /media/uploads/{id}/content | Raw stream, declared content length | 204, server verifies actual bytes |
| F02 | POST /media/uploads/{id}/complete | No body; server computes checksum | 202 MediaStatus |
| F02 | GET /media/{id}/status | Owner only | MediaStatus |
| F02 | DELETE /media/{id} | Owner, unattached asset | 204 or conflict |
| F03 | GET /feed/venues | q?, cursor?, limit | VenueSummary page |
| F04 | GET /feed/people | q, cursor?, limit | Public profile suggestions |
| F08 | GET /feed/people/{id} | — | PublicProfile, viewer follow state |
| F08 | GET /feed/people/{id}/posts | cursor?, limit | Authorized FeedPage |
| F05 | PUT or DELETE /feed/posts/{id}/likes/me | Desired presence/absence | Counts and viewer state |
| F05 | GET /feed/posts/{id}/likes | cursor?, limit | Profile page |
| F06 | GET /feed/posts/{id}/comments | cursor?, limit | Root comment page with reply counts |
| F06 | GET /feed/comments/{id}/replies | cursor?, limit | Reply page |
| F06 | POST /feed/posts/{id}/comments | text, rootId?, mentions[] | 201 CommentDetails |
| F05 | PUT or DELETE /feed/comments/{id}/likes/me | Desired presence/absence | Counts and viewer state |
| F07 | PUT or DELETE /feed/posts/{id}/saved/me | Desired presence/absence | 204 |
| F07 | GET /me/feed/saved | cursor?, limit | FeedPage |
| F07 | PUT /feed/posts/{id}/hidden/me | — | 204 |
| F07 | PUT /feed/people/{id}/muted/me | — | 204 |
| F08 | PUT or DELETE /feed/people/{id}/followers/me | Desired presence/absence | Viewer relationship |
| F10 | POST /feed/posts/{id}/reports | reason enum | 201 reportId/status; repeat returns existing |
| F09 | GET /me/feed/notifications | cursor?, limit | Notifications, unreadCount |
| F09 | PUT /me/feed/notifications/{id}/read | — | ReadAt, unreadCount |
| F09 | POST /me/feed/notifications/read-all | through timestamp or server-issued cutoff | Updated count |

Default limit is 20 and maximum 50. Cursor encodes stable time/id ordering and query context, with integrity protection. All v2 feed routes require authentication. Anonymous v1 reads expose only published public content. Nearby mode requires validated coordinates; radius defaults to 25 km and accepts up to 100 km. Denied location has search/all-feed fallback.

## Models and validation

FeedPage contains `items`, `nextCursor`, `hasMore`. PostDetails contains ID/version, author public profile, text, mentions, tagged venue summary, ordered media with variant URLs/dimensions, publishedAt, likeCount, commentCount, viewer liked/saved state and allowedActions. Counts and actions are server-derived. Never return private identity fields.

UploadSession contains mediaId, method, uploadUrl, requiredHeaders, expiresAt. Limits are defined below. Send API credentials only to the trusted API origin. MediaStatus contains mediaId, status, errorCode, retryable and version. Variants appear in PostDetails after processing. No private filesystem path is returned.

Create request example

```json

{

  "text": "Tonight with @u33333333333333333333333333333333",

  "venueId": "11111111-1111-1111-1111-111111111111",

  "mediaIds": ["22222222-2222-2222-2222-222222222222"],

  "mentions": [{"userId":"33333333-3333-3333-3333-333333333333","start":13,"length":34}]

}

```

Require `Idempotency-Key` for post/comment/report creation and upload-session creation. Scope by caller and operation, persist payload hash/result, return original result on replay and 409 on mismatch. Upload completion is idempotent by asset and checksum. Desired-state PUT/DELETE reactions are safe to retry. Reject missing/foreign/duplicate media IDs, expired sessions, invalid venue IDs and invalid mention spans. Max four images, 6 MiB each, 500 text characters and 280 comment characters. At least text, image or venue is required. Preserve exact submitted text so UTF-16 mention offsets remain valid. Reject cross-post reply roots, self-follow/mute and unknown report reasons.

Report reasons map to stable codes for harassment, hate, spam, privacy and other. Error codes remain English and UI translates them. Use 400 validation, 401 login, 403 forbidden action, 404 unavailable content, 409 state/version conflict, 413 upload too large and 429 upload quota/login rate limiting. Unsupported image types are 400 validation errors.

## Management contracts

Management routes under `/api/v1/moderation` are hosted in Cozy.Api and require persisted UserRole.Admin. These are not automatically granted to Club owners.

| Method/path | Required capability | Model |
|---|---|---|
| GET /posts and /posts/{id} | FeedPostsView | Cursor/filter list and restricted preview |
| POST /posts/{id}/remove or /restore | FeedPostsModerate | reason, expectedVersion; resulting status |
| GET /reports and /reports/{id} | FeedReportsView | Queue/detail with restricted evidence |
| POST /reports/{id}/assign | FeedReportsManage | reviewerId, expectedVersion |
| POST /reports/{id}/resolve | FeedReportsManage | decision, reason, expectedVersion |
| GET /media/jobs | FeedMediaView | status/page/pageSize filters |
| POST /media/{id}/retry | FeedMediaRetry | reason, expectedVersion; 202 |

The capability names above identify audit operations, not Club permission bits. All require the persisted platform Admin role. Provisioning and separate password login are documented in RUNBOOK. No venue-scoped moderation grant is implemented.

## Events

The version-1 media envelope contains EventId, SchemaVersion and MediaId. Trusted consumers load owner, storage key and current state from PostgreSQL. Events are ImageProcessingRequested, ImageProcessingCompleted and ImageProcessingFailed. Durable topic exchange `media.events` routes to `media.image.process` and `media.image.results`; invalid/permanently failed processing is retained in `media.image.dead`. Persistent messages, confirms, ACK after commit, leases and retries guard recovery. The worker consumes result events to reconcile pending posts and also runs periodic reconciliation. Deletion uses durable asset state plus cleanup, without a deletion-event contract.

Notification rows commit atomically with their social mutation; clients poll authorized API snapshots. SignalR notification hints and external push are future extensions. A notification page returns a cutoff captured before its bounded query, fenced against in-flight writers; read-all preserves later arrivals.

## Implemented v2 notes (2026-11-25)

Customer v2 routes require authentication. The `ApiResponse<T>` envelope remains in use; successful deletes/save/hide/mute return 204. `GET /api/v2/feed/people/me` returns the current public profile. Post delete takes `expectedVersion` in the query. Feed modes default to all, nearby defaults to 25 km (maximum 100 km), and limits are 1–50. Post listing uses database keyset pagination over publication time/ID with ASP.NET Data Protection cursors bound to caller, filters and collection. Management post lists additionally accept `status`.

Public profiles currently expose a deterministic unique `u{userId:N}` handle, existing display name, and nullable avatar/bio. There is no profile-edit endpoint in this scope. Mention offsets are UTF-16 offsets into the exact submitted text; text is not trimmed before span validation. Mention text must equal `@` plus the resolved handle. Search matches text, display names and tagged venue names; full deterministic handles also resolve. Venue search matches name/area. `PostDetails` includes optional `likePreview` (up to three public profiles) and `commentPreview` (first root comment).

Management is hosted in Cozy.Api and rechecks the persisted `UserRole.Admin` on every request. Ordinary users and venue staff have no platform moderation access. Posts support removal/restoration, reports support assignment/resolution (`dismiss` or `remove`), and both expose `/posts/{id}/audit` or `/reports/{id}/audit`. A reason and expected version are mandatory for mutations. Report responses currently contain `id`, `reporterId`, `postId`, `reason`, `status`, `reviewerId`, `resolution`, `version`, and `createdAt`. Media jobs use page/pageSize pagination rather than the proposed cursor contract.

Notifications are durable recipient-specific rows committed in the same database transaction as comments, mentions and hearts. There is no push delivery; polling is authoritative. Self-notifications are suppressed. Repeated heart toggles do not create duplicate notifications. Read-all uses a caller-supplied timestamp no later than server time; notification pages provide a server cutoff.

Compatibility: v1 routes and stored legacy text/media/counts remain available, with v1 reads now restricted to Published/Public posts. Historical like totals remain a baseline; the identity list contains only new explicit reactions. Legacy external MediaUrl delivery remains a v1 concern and is not imported into v2 attachments.

Operational limits: social writes currently share a conservative transaction advisory lock, with post then ordered media locks coordinating publication/deletion. Feed, profile, venue, comment, reaction, notification and report lists use database-bounded keyset queries. Nearby filtering currently computes distance from active venue coordinates before selecting eligible post IDs. Profile customization, push notifications, account-deletion retention, multi-region cursor key storage and load/latency benchmarks remain deployment follow-ups.

