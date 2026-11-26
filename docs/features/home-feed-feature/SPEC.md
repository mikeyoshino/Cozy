> The customer Feed, Radar, booking screens and startup animation now use native MAUI. The Android emulator run covers the flows listed in the [device verification record](../mobile-native-migration/DEVICE-VERIFICATION.md). iOS and real Stripe settlement still require verification. See the [native architecture](../mobile-native-migration/ARCHITECTURE.md).


# Home feed feature

Status - Implemented and locally verified on 2026-11-25. Executed evidence and deployment limits are recorded in TEST-CASES.md and RUNBOOK.md.

## Sources

- [Supplied UI](<C:/Users/Admin/Downloads/cozy-home-feed(2).html>) contains the visual reference and interactive community prototype.

- [Supplied architecture](<C:/Users/Admin/Downloads/media-architecture.md>) specifies local media storage, asynchronous processing and future S3 migration.

- Related [venue booking specification](../venue-booking/SPEC.md).

Read [UI](UI.md), [FLOW](FLOW.md), [API](API.md), [DATA-MODEL](DATA-MODEL.md), [PLAN](PLAN.md), [TASKS](TASKS.md) and [TEST-CASES](TEST-CASES.md) together. F IDs connect requirements to screens, APIs and tasks.

## Confirmed requirements and feature inventory

| ID | Feature from mock | Observable behavior |
|---|---|---|
| F01 | Home feed and navigation | Compact header, create button, notification heart, cards, carousel dots, Home/Radar/Saved/Tickets/You |
| F02 | Composer | 500-character text, up to four JPEG/PNG/WebP images, 6 MiB each, remove image, text-only/image-only/check-in-only publication |
| F03 | Check-in | Search venue or area, nearby suggestion, select/change/remove venue, navigate to venue in Radar |
| F04 | Mentions and emoji | Handle autocomplete, insert at cursor, click mention to profile, composer and reply emoji pickers |
| F05 | Hearts | Like/unlike post and comment, count, list of people who liked |
| F06 | Comments | 280-character comments, one reply level, reply target/cancel, preview and total count |
| F07 | Personal content controls | Save/unsave, saved collection, hide post, mute author, confirm/delete own post |
| F08 | Profiles | Avatar, name, handle, bio, follow/unfollow, own posts and saved items |
| F09 | Notifications | Heart/reply/mention, unread indicator, mark read/all read, open post/comment |
| F10 | Reporting | Five reason choices, duplicate report guard, hide reported post |
| F11 | Search and feed modes | Search text/author/venue and all/following/nearby modes open from the header wordmark |
| F12 | Photos | Inline swipe gallery and position dots; full-screen photo viewer exists in code but its action handler is disabled |

User requests persistent frontend, backend APIs and back-office support for these functions. Thai product copy uses localization. Dark/red UI must be compared against the supplied mock. Backend messages use English.

## Repository baseline before implementation

- `src/server/Cozy.Api/Features/Feed/FeedController.cs` already exposes anonymous GET `/api/v1/feed` and authenticated POST `/api/v1/feed/posts`.

- `GetFeedHandler` used offset pagination without a visibility predicate at baseline; implementation now enforces Published/Public visibility.

- `CreatePostHandler` already uses `IRepository<Post>`, `IUnitOfWork` and `ICurrentUser`.

- `Cozy.Domain/Features/Feed/Post.cs` has AuthorUserId, optional VenueId, Text, one MediaUrl, Public/Followers/Group visibility and LikeCount. There is no per-user reaction identity in this aggregate. Check-in-only publication currently fails validation.

- Existing create contract accepts 4,000 characters. `PostConfiguration` has CreatedAt and AuthorUserId indexes. Multi-image, comments, relationships and media lifecycle require new persistence.

- `Cozy.User.App/Features/Feed/FeedViewModel.cs` clears/repopulates posts and loads a Radar hero. This differs from the compact mock header.

- Artist upload endpoints, booking notification records, Club permissions and repository abstractions are potential reuse points. The inspected server code did not establish a generic RabbitMQ media worker. The architecture's reference to existing RabbitMQ requires deployment verification.

## Implemented production rules

Only explicit publish intent plus all media Ready permits public publication. Pending previews are owner-only. Venue tagging is a user-selected check-in, not proof of attendance. A tag never gives authority to publish or moderate as that venue.

Persist hearts, follows, saves, hides and mutes per user with unique keys. Hide/mute filters apply to feed, search and notification navigation. Reports persist independently from personal hiding. Every direct content endpoint rechecks access and deletion state.

## Non-functional requirements

Use bounded cursor pagination, incremental UI updates, lazy media loading and image caching. Preserve scroll, input, caret and carousel position. Reconnect retrieves authoritative state. User actions are idempotent and stale responses cannot overwrite newer choices.

Follow architecture targets of optimistic feedback within 200 ms, 2–3 parallel uploads, and processing within 1 second per image excluding queue wait. These are benchmark targets, not measured guarantees. Enforce image signatures, decoded-pixel limits, EXIF/GPS removal, ownership, quotas, private staging, transactional outbox, consumer leases, retry/DLQ, cleanup and storage monitoring.

## Scope decisions and remaining product options

1. F11 is enabled through the accessible Cozy wordmark search button. Its sheet contains text search and All/Following/Nearby modes; a denied location leaves the current mode available.

2. Images use the final mock's inline carousel and dots. No full-screen viewer is added.

3. New composer limits are 500/280 characters; counting matches mock UTF-16 semantics. Existing 4,000-character posts remain readable.

4. Mock audience is public. New posts are public; existing Followers/Group must never leak through anonymous reads. Group access model needs review.

5. The home feed adopts Home/Radar/Saved/Bookings/You navigation. Existing other screens retain their navigation; Radar, booking history and account destinations are reused. Tagged venues open the existing venue-night detail directly.

6. Confirmed by the user on 2026-11-25 — only Cozy platform administrators may review reports and moderate posts. Venue staff have no moderation authority. Back-office visuals use existing Cozy components because no management mock was supplied.

7. Official venue-authored posts, post/comment editing, unmute management and external push are future product extensions. Nearby radius and authenticated v2 browsing are defined below.

8. Implemented limits are listed below; long-term moderation evidence retention and SLA need operational decisions.

9. The Store app is an existing feed writer. Preserve its contract while migrating to the new API.

## Implementation decisions (2026-11-25)

- Customer APIs are `/api/v2/feed`, `/api/v2/me/feed` and `/api/v2/media`. Existing v1 feed remains compatible and now excludes unpublished/non-public content.

- Moderation APIs use the persisted platform `UserRole.Admin`; a Club permission or client role claim does not grant platform authority. Admin password login is separate from customer OTP. Admin accounts cannot authenticate through the development customer OTP shortcut.

- Public handles are stable collision-free `u{userId:N}` values. Display-name search is supported. Editable handles/profile bios are outside this mock's edit flows.

- New posts are Public. Historical Followers visibility is checked; Group content is not exposed without an established group-membership model.

- Notifications are inserted in the same database transaction as the social action, with unique source keys. No external notification broker or push permission is required for in-app notification delivery.

- Media is private local storage with three WebP variants. Authenticated API delivery replaces direct Nginx static-tree access so pending/removed media cannot leak. S3/CDN migration remains a future provider implementation.

- Default limits: 24-hour unattached expiry, 24 million decoded pixels, 12,000 pixels per dimension, 100 upload sessions/user/hour, three transient retries after the initial attempt, five-minute processing leases. Invalid images cannot be retried as transient jobs.

- Repeated upload creation, identical completed PUTs and completion are safe. A changed payload with the same idempotency key or changed completed image is rejected.

- Author deletion invalidates attached media; periodic cleanup records `PurgedAt`. Moderator removal retains assets for review/restoration. An old worker cannot republish deleted content.

- Operational performance targets remain targets until measured on representative physical devices. A passing local functional suite is not a claim of 1 ms rendering or production-scale capacity.

