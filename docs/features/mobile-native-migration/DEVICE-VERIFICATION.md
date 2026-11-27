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

## Additional local Android run

A separate Windows-hosted run used AVD `Cozy_API_36` (Android 16, Pixel 6 profile, 1080 x 2400 at 420 dpi), the customer API on port 5080, club API on 5181, club website on 5054 and Docker PostgreSQL on 5433. It does not replace the historical run above or establish its unexercised scenarios.

The customer and Store Android builds succeeded after fixing nullable picker input handling and XAML string resources. The mobile executable ran 74 tests without failures or skips against the local customer API. The final customer APK contained no executable HTML, CSS or JavaScript under its assets.

The native Feed flow exercised reactions, saves, comments, composer, saved posts and notifications. Android hardware Back dismissed Feed overlays rather than exiting the app; a separate check dismissed the bookings overlay, then confirmed that Back on the root Feed still returned to the Android launcher. These checks do not establish every booking navigation-stack transition.

The new `feed-text-layout` gate reproduced a doubled text-post gap (27.810 dp instead of 14 dp) and an inset, incorrectly colored separator before correction. It passed afterward, measuring 13.714 dp within native rounding tolerance and finding the archived full-width separator color. The compact header geometry, Feed extending behind floating navigation and footer color also passed. The runner writes `feed-layout-results.json` and the matching PNG/XML; see [test prerequisites](TEST-CASES.md#android-feed-layout-gate).

Archived Feed and Radar browser scenarios ran against `legacy-ui-reference`. A separate same-account/live-data Feed comparison normalized the native content viewport beside Windows Chromium's archived rendering. Historical baseline screenshots were absent from this checkout. Typography, wrapping, avatar decoration and remaining layout differences are not signed off, and Windows system-font rendering is not an Android pixel baseline. This run does not establish full-screen identity, the complete Radar/Booking/Startup visual matrix, iOS or real payment settlement.

## Native authentication preview

Verified on 2026-11-27 in the isolated `feature/auth-login-signup` worktree using `Cozy_API_36`, the preview package `com.cozy.user.authtest`, customer API port 5082 and the owned Docker preview database. The original `com.cozy.user` package/data was preserved. Screenshots, UIAutomator hierarchies and result files are in this run's Copilot session artifacts, `files\native-auth`.

Native email registration, email/password login, secure cold-session restore and logout passed. Phone registration, incorrect OTP, verification, existing-phone login and resend interaction passed with the API-returned development code; this is not real SMS. Backend/pure tests cover expiry, attempts, cooldown, purpose binding, single use, cancellation and token-storage races. The selected backend suite ran 90 cases and the final mobile suite ran 150 cases, without failures or skips. Customer and Store Android builds succeeded; the final customer APK contained no executable web UI assets.

The centered brand and five form states use the shared Cozy inputs. Device checks covered native editors, password masking/Show/Hide, preserved values, secret clearing, the 44 dp visibility target and 150% system font size. The existing Feed flow and text-card layout gate also passed after authentication.

Live font changes after logout initially crashed retained MAUI 10.0.0 Shell fragments through a disposed activity service provider. Disconnecting the handler alone was insufficient. Retirement now synchronously removes only native fragments belonging to that Shell before disconnecting its handler. The persisted `auth-lifecycle` gate passed on the final APK: email session, logout, live 150% font change, usable inputs, original font restoration and the same surviving process with no fatal crash. Signed-out root Back exited cleanly, and relaunch returned to login without exposing protected navigation. The emulator was left at normal font size on login with preview API readiness healthy.

iOS, actual password-manager/autofill delivery, clipboard paste and the complete disabled/read-only device matrix remain unverified. No real SMS, purchases or full-screen pixel-parity claim is made. Checkout-return authentication guards were reviewed; this run does not establish a new real-payment acceptance result.
