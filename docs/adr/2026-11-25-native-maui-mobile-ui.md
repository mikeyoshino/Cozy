# ADR: Native MAUI mobile presentation
Accepted by the user on 2026-11-25. Native sources are implemented. Release validation is in progress.

## Context
The original mobile app mixed native MAUI with WebView-based feed, radar overlay, booking and splash. State, gestures and navigation crossed JavaScript/native boundaries. The requested architecture prohibits this while preserving behavior, contracts and the independent Blazor Admin.

## Decision
Use native XAML/C# presentation and CommunityToolkit.Mvvm in the existing mobile projects. Retain existing API/auth, booking, location, native Maps and backend media architecture. Port browser-owned state into typed view models; extract rather than duplicate existing media services. Use virtualized CollectionView and policy-aware native images. Final releases contain no app-owned WebView, web UI assets or JS bridge.

## Alternatives
Keeping hybrid screens violates the requirement. Rewriting in another mobile framework discards existing native services and increases regression scope. Creating a new mobile backend or layered service framework is unnecessary and conflicts with contract preservation.

## Consequences

Feed, splash, radar, venue nights, booking detail and booking history now have native implementations. The 13 browser assets are archived outside the mobile package. CommunityToolkit.Mvvm 8.4.0 and the existing typed API client are shared by the mobile projects. Native device automation succeeds the four historical browser runners.

Private feed media retains its no-store policy. Explicitly cacheable same-origin public artist images support bounded memory caching and cancellable lookahead. Legacy journal paths and request keys are retained to support upgrades and retry.

New checkout accepts the payment email and displays a PromptPay QR in the native app. Existing hosted sessions can resume through the external browser. Booking confirmation comes from the server after payment verification.

The local mobile suite passed 72/72 with the fixture API. Android visual/interaction parity, iOS build/device coverage, long-scroll memory measurements and live Stripe PromptPay settlement remain release gates. See the [implementation ledger](../features/mobile-native-migration/PROGRESS.md).
