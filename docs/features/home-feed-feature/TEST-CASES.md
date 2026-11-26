# Test cases

Feature IDs map to [SPEC](SPEC.md); tasks map to [TASKS](TASKS.md). Each case needs executable evidence during implementation.

| ID | Layer | Features/tasks | Scenario and expected result |
|---|---|---|---|
| TC01 | Unit | F02/T02 | Empty post rejected; text/photo/check-in-only accepted; 500/280 boundaries and emoji/mention offsets validated consistently |
| TC02 | Integration | F02/T02 | Four accepted images, fifth rejected; 6 MiB boundary, MIME spoof, invalid decode, pixel bomb and traversal rejected |
| TC03 | Integration | F02/T02 | Foreign/expired/rebound media rejected; same idempotency key replays result; changed payload conflicts |
| TC04 | Integration | F02/T03 | Ready-before-create and create-before-ready publish exactly once; no pending asset leaks |
| TC05 | Integration | F02/T03 | Worker crash after files/before SQL, after SQL/before ACK, duplicate deliveries, lease expiry and outbox retry recover |
| TC06 | Integration | F02/T03 | Delete during processing never republishes; cleanup skips referenced/leased media; disk full and broker outage retain recoverable state |
| TC07 | Integration | F01,F11/T04 | Cursor pages have no duplicates across new posts; query-bound cursor misuse rejected; deleted/hidden/muted/restricted posts excluded |
| TC08 | Integration | F05,F07,F08/T05 | Concurrent like/unlike/save/follow retries produce one desired relationship, accurate nonnegative counts and correct viewer state |
| TC09 | Integration | F04,F06/T05 | Cross-post reply root and stale target rejected; one reply level; escaped text and resolved mention IDs; retry creates one comment |
| TC10 | Integration | F09/T06 | Notification dedupe, recipient authorization, self-notification policy, read-all cutoff and deleted-target handling |
| TC11 | Integration | F10/T06 | Report reason required, duplicate returns existing report, report/hide atomic, reviewer version conflict and audit enforced |
| TC12 | Security | F10/T08 | Customer and ordinary venue owner cannot moderate other users; platform permission required; scoped staff cannot cross venues |
| TC13 | E2E | F02,T07 | Select photos, type, check in, mention, publish during processing, kill/relaunch and reconnect; recover one post and preserve order |
| TC14 | E2E | F01,F05–F09/T07 | Hearts/comments/follow/save update without page refresh or scroll jump; failed optimistic action rolls back only its version |
| TC15 | E2E | F03/T07 | Denied location supports search; actual tagged venue opens correct Radar/booking; return restores feed |
| TC16 | Visual | All/T07,T08 | Match mock at equal viewport; Thai text, icons, modal heights, gallery, keyboard focus, accessibility and reduced motion checked |
| TC17 | Migration | All/T09 | Old v1 mobile/store requests work; legacy long text and image remain readable; restricted legacy posts never leak |
| TC18 | Operations | F02/T09 | Restore DB/files/broker, verify media references; benchmark queue wait, encoding, upload, feed latency and optimistic response |

F11 search/modes open from the wordmark; F12 remains the mock's inline gallery, with no full-screen viewer. Back-office visuals use shared Cozy components. Verify media removal through cached URLs according to the approved cache/retention policy, including unauthorized direct asset requests.

## Platform administrator setup and executed back-office checks (2026-11-25)

The back office is `/admin/login` and `/admin/feed` in Cozy.Club.Web. Configure `PlatformApi:BaseUrl` with the customer Cozy.Api origin. HTTPS is required for the secure session cookie. Tokens remain in a server-side memory cache; sessions expire after 25 minutes and a Web restart requires signing in again. A multi-instance deployment needs sticky sessions or a shared session-store implementation.

Platform administration uses an existing database `User` with `Role = Admin`, provisioned out of band by an authorized operator. Venue owners, Store accounts, and Club roles do not receive this permission. There is no default administrator or password. The MVP customer OTP endpoint rejects Admin identities because its OTP provider is not implemented.

Configure the API through user secrets or the deployment secret store:

```text

PlatformAdmin:Credentials:0:UserId = existing-admin-user-guid

PlatformAdmin:Credentials:0:PasswordHash = iterations.base64Salt.base64Hash

```

Hashes use PBKDF2-HMAC-SHA256, a random salt of at least 16 bytes, a 32-byte derived key, and 210000–2000000 iterations. For example, generate a hash locally without displaying the password:

```python

import base64, getpass, hashlib, secrets

password = getpass.getpass('Administrator password: ')

salt = secrets.token_bytes(16)

digest = hashlib.pbkdf2_hmac('sha256', password.encode(), salt, 600000, 32)

print('600000.' + base64.b64encode(salt).decode() + '.' + base64.b64encode(digest).decode())

```

POST `/api/v1/admin/auth/login` accepts `phoneNumber` and `password`, checks the stored Admin identity and configured hash, and rate-limits attempts. API moderation rechecks database role on every request. Web forms use antiforgery validation and an encrypted HttpOnly/Secure cookie containing only an opaque session identifier, not an API token.

Verification completed against actual PostgreSQL/API and Chromium (API `http://127.0.0.1:5186`, isolated HTTPS Web `https://localhost:7198`):

- Administrator login/logout and unauthenticated redirect to the administrator login.

- Post detail, removal, restoration, reason capture, optimistic version updates, and audit display.

- Report assignment to the current administrator, dismissal, state changes, and combined post/report audit history.

- Post cursor next/previous, text search, post status filtering, and report status filtering.

- Media job list and retry of an isolated transient-failure fixture; permanently invalid images do not offer retry.

- Six dedicated authentication tests cover missing provisioning, wrong password, User/Store rejection, correct Admin login, and blocking Admin login through unverified OTP.

API and Web builds passed. The local `dotnet test` runner encountered a named-pipe permission failure; the built xUnit runner executed all six authentication cases successfully:

```powershell

dotnet tests/Cozy.Api.UnitTests/bin/Debug/net10.0/Cozy.Api.UnitTests.dll -class '*PlatformAdminAuthTests'

```

Local review screenshots and browser verification scripts are under ignored `.scratch/home-feed-admin/` (`posts.png`, `report-detail.png`, `media.png`, `media-retried.png`). The isolated test credential file stays there and is not part of source or production configuration. These screenshots are local verification artifacts, not committed golden images.

Additional final checks: the localized back office rendered in Thai and English (`?culture=en-US`). Published images decoded through the same-origin administrator proxy. After removal the administrator proxy still returned the image while anonymous API access returned 404; restoration succeeded. Screenshot: `.scratch/home-feed-admin/removed-image-preview.png`. An attached valid-image post seeded into transient Failed state recovered through administrator media retry (202), the real worker, and automatic republication to Published (`.scratch/home-feed-admin/attached-retry.py`).

## Native Android evidence

The current emulator run exercises feed likes, saved posts, comments, composer and notifications. A selected image was compressed and streamed, reached Ready in the worker, and appeared in a published post. An offline publication attempt retained the draft and attachment through force-stop. The current mobile executable passed 72/72. Device artifacts and scope are in the [verification record](../mobile-native-migration/DEVICE-VERIFICATION.md).

## Historical browser-era execution evidence (2026-11-25)

- Parent verification: 35 feed/media/admin-auth cases passed, zero failures/skips (including 8 real PostgreSQL social integration tests). The notification snapshot race regression passes in this baseline.

- Mobile regression assembly: 45 passed, zero failures/skips, with `COZY_API_URL=http://127.0.0.1:5186`. This includes live legacy feed/Radar/error-contract coverage.

- `tests/integration/home_feed_social.py`: 49 real HTTP contract assertions passed across all social endpoint families, normal-user moderation denial, mention validation, idempotency, comments/replies, reactions, saves, modes, notification recipient access, report/hide/mute and deletion.

- `tests/integration/home_feed_media.py`: real API/PostgreSQL/RabbitMQ/worker pipeline passed. Checks 3 WebP variants/dimensions, publication gate, upload replays/conflicts, ownership, anonymous delivery revocation and permanent invalid-image failure. Request count varies with status polls.

- `tests/integration/home_feed_recovery.py`: worker stopped/restarted, expired processing lease recovered, pending post published, duplicate redelivery produced exactly 3 variants, malformed messages moved to DLQ without blocking work, author deletion removed staging/variants and persisted PurgedAt.

- `tests/visual/home_feed_mobile.py`: 32 browser flow groups, 71 bridge requests, zero console errors. Controlled responses exercise failures/rollbacks/retries. First-photo geometry matched reference exactly at 390?844: x0, y130, width390, height487.5. Local images/geometry/results are `.scratch/home-feed-final-visual/`.

- PostgreSQL modest-fixture measurement: 101 posts plus 100 comments/likes/reports/notifications; a 20-post feed page measured 98.3 ms in one local run. This is evidence of a bounded page, not a production percentile/SLA.

### Coverage boundaries

Browser tests use controlled API responses for deterministic UI error injection; HTTP tests and device tests separately verify real integration. Test fixtures do not imply visual equality for different user data, translated text, OS keyboards or accessibility font scaling. No physical-device performance guarantee, production-volume load test, real disk-full drill, or complete deployed backup restoration has been claimed. These operational checks remain in RUNBOOK. Semantic flow tests and code review cover denial, duplicate delivery and stale-write boundaries without exhausting every possible thread schedule.


Final review regressions also cover handle-based mention insertion, numeric API error parsing, authoritative unread counts, gallery-position preservation, account-session cancellation/journal isolation, permanent pending failure removal, immediate-published pending-card removal, and crash-abandoned temporary-file cleanup.

The final browser run additionally asserts that the exact image DOM node survives a reaction and that an immediately published post leaves no stale pending card. This prevents image reload/flicker while preserving gallery position.

Historical WebView Android build/install: zero warnings/errors, emulator-5554. The checked-in `tests/visual/home_feed_device.py` passed seven live/offline/restart flow groups. Final native assertions confirm unchanged image DOM through reactions, correct like-preview membership, loaded medium rendition and zero stale pending cards. Evidence: `.temp/home-feed-mobile/native-final-results.json`, `native-final-clean-feed.png`, and `build.log`. iOS/macOS device verification is not included.
