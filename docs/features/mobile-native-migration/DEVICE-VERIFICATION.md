# Native migration device verification

Verified on 2026-11-25, branch `refactor/native-maui-mobile`, Windows host and Android emulator `pixel_7_-_api_36` (1080 × 2400). The installed application is `com.cozy.user`, using the local API at `http://10.0.2.2:5186`. PostgreSQL, RabbitMQ and the media worker ran locally. Payments used the Development simulator; no real money was charged.

## Evidence and results

Evidence is stored under `.temp/native-migration/`; device screenshots and UIAutomator trees are in `device/`. These are local test artifacts, not public assets. `tests/visual/native_mobile.py` controls native Android views through ADB and checks that the hierarchy contains no WebView. It does not inject JavaScript or add a test bridge to production.

| Flow | Observed result | Evidence |
| --- | --- | --- |
| Signed-in feed | Native post cards, image gallery, outline actions and floating navigation render. Likes, saves, comments, saved timeline and notifications open without browser navigation. | `device/feed-results.json`, `feed-signed-in.png`, `feed-comments.png`, `feed-notifications.png` |
| Native media | Android file picker selected the test JPEG. Compression/upload completed, the background worker marked it ready, and the published image appeared in the feed. | `native-picker.png`, `composer-uploaded.png`, `feed-image-final.png` |
| Persistent drafts | An offline publish attempt followed by force-stop/relaunch retained the draft text and uploaded attachment. Radios were restored in the runner's `finally`. | `device/draft-results.json`, `draft-restored-offline.png` |
| Radius and clustering | Dragging 5 to 28 km grouped the seven fixture venues while the filter stayed open. Clicking the cluster zoomed in and exposed all seven individual venues. | `device/radar-results.json`, `radar-filter-29km.png`, `radar-cluster-expanded.png` |
| Venue selection | Camera moved to the selected venue. Only the selected pin had the red animated ring; the sheet displayed the venue cover and artist lineup. No visible venue labels or LIVE badges were added to map pins. | `radar-venue.png` |
| Future dates | November 27 could be selected once on the venue screen, and that service date carried into the options screen. | `booking-future-date.png`, `booking-future-choices.png` |
| Party size | Changing four to five guests updated eligibility. UIAutomator reported unchanged bounds for T01, T02 and T03. | `booking-future-choices.xml`, `booking-party-five.xml` |
| Table booking | Selected T01, entered name/email, accepted policy, completed simulated checkout and reopened the confirmed booking through history. | `booking-review.png`, `booking-confirmed.png`, `history-final.png` |
| Admission QR | The native QR overlay opened above the confirmed page. A layering defect found in the first emulator pass was fixed and retested. | `booking-pass-final.png` |
| Ticket booking | Future event tiers loaded, quantity selection produced a review hold, and Back released the unpaid hold. | `booking-tickets.png`, `booking-ticket-review.png` |
| Deals | The future deal loaded with its inclusions, use window, inventory and sold-out restriction. The unavailable fixture was not purchased. | `booking-deals.png` |
| Packaging | A clean Android build removed all thirteen stale executable web assets. ZIP inspection returned zero `.html`, `.css` or `.js` files under APK assets. Source-wide architecture tests also reject browser hosts and bridges. | `build.log`, `NativeMapArchitectureTests` |

## Automated checks

- Mobile unit/integration suite: **74 passed, zero failed or skipped**, with `COZY_API_URL` set to the local API. Includes cursor cancellation/deduplication, account resets, draft migration/recovery, image caching policy, streamed requests, checkout validation, QR expiry and unusable admission entitlements.
- PostgreSQL booking transaction suite: **21 passed, zero skipped**, using isolated databases created and removed by the suite. Covers holds, concurrency, inventory, checkout recovery and late captures.
- Stripe provider suite: **5 passed**, exercising provider requests and signed callback validation. This does not prove live Stripe account readiness.
- Customer API, customer Android and Store Android builds completed without warnings or errors. `dotnet format` was run on the affected mobile code and payment implementation; the Admin application was not modified by this migration.

The local xUnit executable was used because this Windows session denied the test platform's IPC pipe. Its temporary directory was redirected into the workspace; the reported tests actually executed.

## Corrections found during verification

Corrected overlapping native pins, cluster re-expansion, selected-pin animation lifecycle, cover cropping, venue back-button width, two-line date controls, localization placeholders, disabled booking-action appearance, feed sheet geometry, private-image reloads on reaction updates and QR overlay stacking. Review also corrected cross-account feed state, composer mutation races, stale admission codes, offline checkout navigation and expired-session recovery. Profile re-entry refreshes identity; a 401 returns to sign-in while transient server failures preserve the known signed-in state. Two regression tests cover the session distinction.

## Limits of this evidence

This is native Android functional evidence and manual visual comparison, **not a claim of 100% pixel identity**. The baseline screenshots are under `baseline/`; the approved mock files and archived legacy UI remain linked in the feature documents. Native typography, system picker, keyboard and accessibility need platform-specific review.

iOS compilation/device behavior, signing and Maps configuration remain unverified on this Windows machine. Real Stripe PromptPay issuance/settlement, bank-app save/share interoperability and live webhook delivery require a configured Stripe test account and device test. Development confirmation and the admission QR are distinct from a bank payment QR. The sold-out deal fixture verifies rejection but does not exercise a successful deal purchase on device.

The 1,000-post scroll probe uses uniquely marked local text fixtures and removes only its own rows in `finally`. Its metrics and traversal extent are recorded in `device/stress-results.json`; this is not an image-heavy or physical-device performance benchmark. No 1 ms rendering claim is made.
