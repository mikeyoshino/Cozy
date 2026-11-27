# Migration acceptance and traceability
All scenarios below are planned, not executed by the documentation task.

| ID | Requirement / surfaces | Phase | Required evidence |
|---|---|---|---|
| N01 | No web UI anywhere in mobile | P7 | Source scan for hosts/bridge/evaluation; APK/IPA asset inspection; native view hierarchy on every route; Admin excluded |
| N02 | Toolkit without duplicate layers | P1 | Core unit tests, Store build/navigation/commands, DI ownership review |
| N03 | Cursor feed and virtualization | P3 | 1,000-post scroll; bounded realized cells/images; concurrent threshold events cause one request; stale query ignored; duplicate IDs/end cursor/error retry |
| N04 | Images and privacy | P2/P3 | Cancellation/recycling, eligible cache hit/expiry/prefetch; no-store never persisted/reused as HTTP cache; logout/revocation/account isolation |
| N05 | Selection/compression/upload | P2/P4 | 0/1/4/5 files, invalid/oversized input, EXIF, memory limits, Android/iOS; streaming assertions; timeout at create/upload/complete; stable keys and no duplicate post |
| N06 | Durable drafts | P2/P4 | Existing journal import, process kill/restart at each upload step, corrupt JSON/missing photo, schema backup, account switch during request, logout and retry |
| N07 | All feed actions | P4 | Search/modes, gallery, composer, mentions, replies, reaction rapid toggles/rollback, save/hide/mute, follow/profile, report, notifications/read pagination; offline/resume |
| N08 | Booking rules | P5 | Date chosen once, lineup/banner, table/ticket/deal/party selection, simultaneous last-stock requests, one table/night, hold expiry/server clock, stale price and forbidden requests |
| N09 | Payments/history | P5 | External Stripe success/cancel/failure, delayed webhook, browser return/resume/process death, idempotent retries, history legacy links, QR and cancellation; server remains authority |
| N10 | Radar | P6 | Radius 1/5/16/30km, stable location, live filter before dismissal, cluster tap includes members, zoom threshold boundaries, native pan/pinch, smooth selected camera, artist/venue photos, no LIVE/labels/white flash |
| N11 | Startup/navigation | P7 | Cold/warm start, native logo animation, back stack, checkout recovery once, deep links, permissions denied, no unnecessary offscreen map work |
| N12 | Visual/accessibility parity | P3-P7 | Approved mock/current screenshots on matching viewport, Thai/font sizes, safe areas, keyboard, large text, screen reader names, focus and reduced motion |
| N13 | Performance | P3/P6/P7 | Release builds on agreed devices; compare cold-start/frame-time percentiles/memory/network with baseline; image decode off UI thread; no unsupported 1ms claim |
| N14 | Backend/Admin unchanged | All | Contract fixture comparisons, existing backend tests; source diff excludes server and Admin production changes |

Unit tests belong in tests/Cozy.Mobile.Tests for pure state/cursor/idempotency/algorithm behavior. Integration tests use fake HTTP and real durable temporary files; assert exact current contracts. Native UI automation needs Android accessibility/UIAutomator and iOS XCUITest-compatible drivers (Appium is a candidate, not an installed dependency). Browser/CDP tests cannot prove native behavior. Preserve their fixtures and visual references until native replacements cover the same assertions.

Before final release, run builds/tests on both target platforms, dotnet format verification, contract regression and visual/manual payment/maps checks. Record device, OS, build configuration, failures and accepted differences. Documentation-only review does not constitute these results.

## Android Feed layout gate

With the signed-in Feed idle and its caught-up footer visible, set `ADB` to the Android SDK's `adb.exe` and run `python tests\visual\native_mobile.py --flow feed-layout`. This flow also requires Pillow, already used by the booking visual runner.

The gate measures the archived compact header's button inset, center and dimensions in density-independent units, verifies that the feed continues behind the floating navigation, and samples the footer's muted text color. It writes the screenshot, hierarchy and `feed-layout-results.json` under `.temp/native-migration/device`. Geometry allows one physical pixel plus 0.1 dp for native layout rounding. These assertions do not establish full-screen pixel identity.

For a text-only Feed fixture without media or avatar images, use `--flow feed-text-layout` to additionally check the 14 dp gap between the first post header and its actions, and the full-width translucent post separator. This catches native stack spacing that incorrectly adds both adjacent CSS margins instead of their collapsed value. Both layout flows are read-only.

The historical Feed, Booking and Radar browser runners load executable UI from `legacy-ui-reference`, not the removed mobile `Resources/Raw` files. They remain reference checks, not native device acceptance.

## Android authentication gates

For the isolated preview, set `COZY_NATIVE_PACKAGE=com.cozy.user.authtest`, `ADB` to the SDK executable and `COZY_NATIVE_OUTPUT` to an owned artifact directory. The preview must use the matching isolated API/database. Never clear `com.cozy.user` data.

`python tests\visual\native_mobile.py --flow auth` starts signed out and exercises native email registration, secure session restart, logout and email login. `--flow auth-inputs` starts signed out and checks the native editor, password masking/visibility, minimum touch target and secret clearing. `--flow auth-phone` starts signed in and exercises phone registration, incorrect OTP and existing-phone login, using only the API-returned development hint.

`--flow auth-lifecycle` starts signed out at normal system font size, runs email authentication, logs out of the authenticated Shell, and changes font size to 150% without terminating the process. It requires the same process to survive, exercises inputs, restores the original setting in `finally`, checks the process crash buffer and leaves login visible. A signed-out cold start alone cannot detect retained Shell fragments using a disposed activity scope.

UIAutomator may temporarily fail to obtain an idle hierarchy during startup or the OTP countdown; bounded retries do not change production timing. These gates do not establish real SMS, actual password-manager/autofill delivery, clipboard paste, the complete disabled/read-only device matrix or iOS behavior.
