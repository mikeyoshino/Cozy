# Native mobile migration progress

The native customer UI is implemented on `refactor/native-maui-mobile`. The release criteria still require final Android and iOS device evidence. The original functional and visual requirements remain in the [plan](PLAN.md) and [test cases](TEST-CASES.md).

| Phase | Implemented | Verification still required |
| --- | --- | --- |
| P0 | Captured the pre-migration APK and Android feed/radar screenshots. Archived the 13 original HTML/CSS/JS files as comparison evidence. | Review remaining screens and interactions against the approved references on both platforms. |
| P1 | CommunityToolkit.Mvvm 8.4.0, typed feed/social/media routes and compatible PromptPay fields use the existing client, authentication and DI. Store's Android build completed with zero warnings and errors. | Store UI regression on device. |
| P2 | Account-scoped legacy journal loading, atomic replacement and backup recovery, picker/compression, streamed uploads, stable request keys and bounded transient retry. | Kill/resume during a live upload, cross-account stress, iOS orientation and downgrade recovery. |
| P3 | Native cursor CollectionView, post cards and gallery. Private feed images stream on demand. Header-aware public artist image prefetch looks ahead two posts. | Measure 1,000-post realization, memory and scroll stability. Compare latest feed screenshots. |
| P4 | Native composer, search, profiles, notifications, threads, mentions, reactions, saved posts, moderation and visibility-aware status refresh. | Device checks for all mutations, retry behavior and keyboard/sheet interactions. |
| P5 | Native venue nights, floor controls, tickets/deals, review, history, pass and payment QR with server-authoritative state. | Exercise the full device booking lifecycle and real Stripe PromptPay settlement. |
| P6 | Native radar overlay, camera, venue pins, grouping, search/filters and venue sheets. Android/iOS-specific map rendering exists. | Validate camera/marker behavior and visual parity on configured Android and iOS maps. |
| P7 | Native startup animation and location warmup. App-owned WebView hosts and executable UI web assets were removed from mobile source. | Complete the remaining device matrix and run the iOS release regression. |

## Recorded checks

- The mobile test project built without warnings or errors. With `COZY_API_URL=http://127.0.0.1:5186`, its built xUnit executable ran **74 tests with 74 passes and zero skips**. These include policy-aware image loading, cancellation, legacy drafts, cursor races, account reset, native checkout validation and QR expiry.
- The local API booking transaction suite reported **21 passes**. The integration owner also verified **five Stripe provider tests and one PromptPay transaction case**. These fixture runs exercise provider handling and database state transitions. No live payment settlement has been verified.
- The pre-migration baseline had 42 mobile tests passing and three live tests skipped. The first Toolkit/cursor build had 46 passing and three skipped. Those counts describe earlier revisions.
- The native Android emulator exercised feed reactions/saving/comments/composer/notifications, picked and published a worker-processed image, and restored an offline draft with its attachment after force-stop. The MOON date/table/review flow confirmed through the development payment provider and opened history. Radar changed from 5 to 28 km, updated clusters before the filter closed, and revealed all seven venues after the group tap. The clean APK contained zero HTML/CSS/JS files. See the [device verification record](DEVICE-VERIFICATION.md).
- The Store Android build completed with zero warnings. iOS and real Stripe PromptPay settlement remain unverified. The recorded flows establish only the scenarios exercised.

Details are in the [feed report](FEED-IMPLEMENTATION.md) and [booking report](BOOKING-IMPLEMENTATION.md). Historical browser runners target the archived implementation. The native Android device runner is `tests/visual/native_mobile.py`.
