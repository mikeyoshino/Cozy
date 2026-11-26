# Mobile dependency inventory and native mapping
Inspected 2026-11-25. The table records the original dependencies and their migration targets. Paths are relative to src/mobile/Cozy.User.App unless stated otherwise.

| Existing component | Dependency / behavior | Native replacement and reuse |
|---|---|---|
| Features/Feed/FeedDocument.cs, FeedPage.xaml.cs | WebView, feed.invalid bridge, window.cozyFeed; raw HTTP, journals, selection/upload | XAML feed + Toolkit VM; existing API client extended; extract existing durable media logic |
| Resources/Raw/feed/index.html, feed.css, feed.js | Feed, search, pagination, gallery, composer, comments/replies, mentions, reactions, saved posts, profiles/follows, reports, notifications | Virtualized CollectionView; native sheets/forms/gallery; per-item optimistic state |
| Features/Startup/StartupSplash.cs; Resources/Raw/cozy-splash.html | WebView, inline CSS/JS and ready callback | OS launch assets plus XAML animation; preserve checkout recovery and startup lifecycle |
| Features/Radar/RadarPage.xaml/.cs | WebView overlay, radar.invalid and window.radar | Native overlays and direct map camera/tap callbacks |
| Resources/Raw/radar/index.html, radar.css, radar.js | Filters, gestures, clustering, sheets and selection | Port active JS algorithms to C#; reuse RadarProjection and RadarViewModel where equivalent |
| RadarPageNativePins.cs | Existing MPowerKit.GoogleMaps behind input-transparent overlay | Retain map SDK; map receives gestures directly |
| Platforms/Android/RadarCameraBridge.cs | Android.Webkit, AddJavascriptInterface CozyMapCamera, touch forwarding | Remove bridge after extracting native setup and camera behavior |
| Platforms/Android/RadarMapSymbols.cs, RadarMarkerArtwork.cs | Native markers consume JS layout payloads | Retain drawing/cache logic, consume typed C# layout; implement iOS equivalent |
| Features/Bookings/NightDocument.cs | WebView, booking.invalid, window.cozyBooking | Native shared booking presentation components |
| VenueNightPage.cs, VenueNightPageChoices.cs | Date, lineup, ticket/table selection and party sheets | XAML pages/sheets; reuse NightSelection, ReservationDraft and existing API contracts |
| BookingDetailPage.cs | Review, hold clock, checkout, QR, cancellation | Native review/pass, new PromptPay QR, external continuation for existing hosted sessions |
| BookingsPage.xaml.cs | Web history branch plus native legacy venue branch | Native history preserving both entry paths, cached state and recovery |
| Resources/Raw/booking/index.html, booking.css, live.css, booking.js, history.js, flow.js | Booking screens and state presentation | Native forms, native floor-plan drawing/accessible table controls |
| AppShell.xaml.cs | Offscreen Radar WebView preparation | Remove document warmup; retain useful location/lifecycle preparation |

## Current implementation

The four original WebView hosts and their bridges were removed. All 13 executable HTML/CSS/JS assets now reside in [legacy-ui-reference](legacy-ui-reference/). The native app still uses licensed font metadata and static artwork such as `booking/venue-art.png`, `radar/scene.png` and `radar/streets.svg`.

- **Feed** uses FeedPage, FeedCard, FeedTimeline, FeedDraftStore, FeedPhotoPicker and the typed CozyApi feed/media methods. CommunityToolkit.Mvvm 8.4.0 supplies observable state and commands. Same-origin public artist images may use PublicImageCache under response-header limits.
- **Booking** uses NightSurface.xaml, VenueNightView, NightFloor, BookingDetailView and BookingHistoryView. BookingCheckoutModel validates new PromptPay submissions. NightSelection, PendingHoldStore, CheckoutRecovery, NightSignIn and existing venue subscriptions remain shared.
- **Radar and startup** use native RadarPage controls, RadarMarkerLayer, platform marker artwork, a native startup animation and location warmup. Shared DI still owns secure credentials, location and the typed HttpClient.
- **Store** built for Android with the shared Toolkit changes. Device regression and independent iOS verification remain open.

Preserve radius up to 30km, invariant user location, camera-scale grouping, cluster-tap bounds, smooth venue focus, realtime filters, selected-only effects, artist map photos and venue sheet photos. Do not reintroduce map venue labels/LIVE badges or white reloads.

## Test dependencies
Existing tests/visual/home_feed_mobile.py, home_feed_device.py, booking_mobile.py and radar_cluster.py depend on browser assets/CDP/JS. These four scripts are historical browser comparisons. The Android device runner is `tests/visual/native_mobile.py`. Native release gates also require physical iOS evidence. Reuse booking-floor.json fixtures and Core unit tests. Compatible PromptPay contract additions have separate provider and transaction coverage.

Mock references: Downloads/cozy-home-feed(2).html, Downloads/cozy-booking-flow.html, Downloads/cozy-splash.html and docs/hosey-radar-mobile.html. Compare against current approved behavior as well as mocks: later user corrections supersede old mock labels and interactions. External Downloads files are not portable; capture reviewed baselines in repository documentation before implementation.
