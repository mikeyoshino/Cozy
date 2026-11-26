# Native mobile architecture
The user approved this architecture on 2026-11-25. The native implementation is under device validation. See the [implementation ledger](PROGRESS.md).

## Decision and scope
All application-owned mobile UI will use MAUI XAML/C# and CommunityToolkit.Mvvm. No WebView, HybridWebView, Blazor Hybrid, HTML/CSS/JavaScript UI or JavaScript/native bridge may ship in the final mobile release. Keep the Blazor Admin unchanged. Keep existing API contracts, PostgreSQL, RabbitMQ, local media storage, background processing and storage abstractions for future S3 migration.

## Project responsibilities
Current mobile projects remain: Cozy.Mobile.Core (platform-independent logic), Cozy.Mobile.Shared (MAUI platform services), Cozy.User.App and Cozy.Store.App. Do not introduce another application/domain layer or HTTP client.

Core retains ICozyApi/CozyApi, booking state, PendingHoldStore, RadarViewModel and venue realtime subscriptions. CozyApiFeed and CozyApiMedia implement feed v2, social and streamed media operations on the existing client. FeedTimeline uses Toolkit observable state and commands. The handwritten command/observable base has been removed. Store consumes the same shared Core project.

Shared retains SecureAuthStore, BearerTokenHandler, location and dependency injection. FeedPhotoPicker prepares native picker results. Core FeedDraftStore persists account-scoped JSON and backups. The native composer coordinates uploads and publication using the typed API.

User App owns XAML pages, reusable native views, native animation and platform map handlers. Keep Shell navigation, red/black resources, Thai localization, native tab bar and existing business rules. Separate XAML from code-behind; keep business state in view models. No new global navigation framework.

## Feed rendering and state
Use a CollectionView in a bounded Grid row, never inside a vertical ScrollView. Bind observable item collections on the UI thread. Use compiled bindings and stable post identity; update individual rows rather than replacing the source for reactions or polling. RemainingItemsThreshold requests opaque server cursors with one in-flight request per query generation. Cancel stale requests on query/account changes, deduplicate IDs and preserve scroll anchors/gallery position. Keep refresh, end-of-list and retry states distinct.

Use bounded image loading with cancellation, request coalescing, lazy visible-item loading and limited next-item prefetch only when response policy allows. Recycle native cells and release decoded images when no longer needed. Do not retain base64 images in view models. Measure realization and memory with 1,000 posts before setting production budgets.

## Media and persistence
Reuse native selection and compression behavior: maximum four photos, bounded source reads, EXIF normalization, sampled decoding, 1600-pixel long edge and JPEG quality 86. Verify iOS orientation and memory separately. Stream files through authenticated HTTP; never buffer entire uploads as strings. Preserve existing session/create/complete API and stable idempotency keys across process death and retries.

Import existing account-scoped AppDataDirectory/feed journals (draft.json, pending.json, photos.json and local JPEG files), preserving account hash and keys. Add versioned, atomic journal migration with backup and corrupt/missing-file recovery. Do not repost acknowledged submissions. Retry transient failures with bounded backoff and fresh streams; show permanent failures. Cancel work on account changes and prevent old responses from mutating the new account. Optimistic reactions reconcile or roll back without clearing the feed.

Keep venue SignalR and snapshot reconciliation. Feed currently uses polling; preserve visibility-aware polling without inventing a new backend event contract.

## Approved decisions and open validation

1. Feed media retains the server's `Cache-Control: private, no-store` policy. The authenticated client streams these variants only for display. Public artist media on the configured origin can enter an 8 MiB, 24-entry memory cache. Each entry must be an explicitly public, fresh response up to 1 MiB. A speculative request checks headers with HEAD and checks again on GET. The pipeline skips private, no-store, no-cache, expired, varying and cookie-bearing responses. Up to two lookahead requests run concurrently. Query/account changes and page disappearance cancel speculative work.
2. New bookings use native PromptPay review and QR presentation. The API retains compatibility with previous checkout clients. The app collects the email, renders the returned payment payload using QRCoder, and follows server state on refresh/resume. Existing hosted sessions can continue in the external system browser. Live Stripe settlement and device QR export still require verification.
3. Native radar, startup and booking presentation replace their JavaScript hosts. iOS Maps configuration, release signing and visual parity require Mac/Xcode/device validation. The [ledger](PROGRESS.md) records available evidence.

## Non-functional requirements
Preserve access control, media revocation, idempotency, one-table-per-night rules and authoritative server inventory/payment status. No secrets or tokens in logs, journals or image keys. Retain accessibility, Thai text, safe-area/keyboard/back behavior and reduced-motion support. Establish release-build device baselines for first paint, frame timing, memory and network traffic; do not promise 1ms frame times.

Static image/vector assets and map-style JSON remain allowed. HTML mockups may remain documentation references outside mobile packages. Framework assemblies containing WebView types are not app usage; acceptance checks app-owned instances, source and packaged assets.

References: [inventory](INVENTORY.md), [plan](PLAN.md), [acceptance](TEST-CASES.md), [ADR](../../adr/2026-11-25-native-maui-mobile-ui.md).

Technical references: [Toolkit](https://learn.microsoft.com/en-us/dotnet/communitytoolkit/mvvm/), [CollectionView incremental loading](https://learn.microsoft.com/en-us/dotnet/maui/user-interface/controls/collectionview/populate-data?view=net-maui-10.0).
