# Native mobile migration plan
Implementation is authorized on `refactor/native-maui-mobile`. All six surfaces have native implementations. Android emulator checks, iOS device evidence and real Stripe payment verification remain open. See [phase status and test results](PROGRESS.md).
Goal: preserve existing behavior and APIs while replacing every app-owned web UI.
Architecture/spec: [ARCHITECTURE.md](ARCHITECTURE.md). Stack: existing .NET 10 MAUI projects plus CommunityToolkit.Mvvm.
Global constraints: no Admin changes, duplicate HTTP/auth services or final web fallback. Payment backend changes are permitted only for the requested native PromptPay QR flow, preserving existing callers. Each phase depends on the preceding phase; temporary mixed UI is development-only, not final acceptance.

| Phase | Approved implementation scope | Acceptance |
|---|---|---|
| P0 Review and baseline | Resolve media caching and Stripe assumptions; record Android/iOS devices; capture approved screen/interaction baselines; enumerate route and API fixtures | Review decisions recorded; every inventory row mapped to tests |
| P1 Shared foundations | Update Core/Mvvm base and commands to Toolkit; update Core/Api ICozyApi/CozyApi with typed feed/media partial files; reuse Shared DI/auth; update affected Radar/Profile/Store consumers | Existing Core/Store tests pass; API method/path/body/envelope unchanged; no second HttpClient/auth store |
| P2 Media and drafts | Extract FeedDocument journal/upload logic into Core feed services and Shared platform photo preparation; introduce one policy-aware native image pipeline | Old drafts/pending uploads survive upgrade and account switches; streaming, retry, EXIF and cache-policy tests pass |
| P3 Feed read UI | Replace legacy FeedViewModel; create native FeedPage and reusable native post/gallery views; implement cursor/search/loading state | Virtualization, stable viewport, lazy loading, eligible prefetch and visual baselines pass |
| P4 Feed write/social | Native composer and all social sheets; comments/replies/mentions, saves/hide/mute, follows/reports, notifications; durable upload and optimistic reconciliation | Every existing feed action succeeds, fails and retries without full-screen reload or duplicate submissions |
| P5 Booking | Replace NightDocument consumers with XAML/code-behind and view models; native floor plan, date/party/deals, review/history/pass; preserve native legacy entry path | Hold expiry, stock race, one-table/night, payment return/process death and QR behavior pass |
| P6 Radar | Port active JS clustering/camera rules; refactor native marker inputs; direct map gestures; Android/iOS overlays and fallback | Radius/grouping/filter/selection and smooth-camera tests pass on both platforms |
| P7 Startup and removal | Replace StartupSplash and AppShell document warmup; delete bridge/13 web assets/obsolete hosts after all callers migrated; replace CDP test gates | No app-owned web host or JS bridge, no packaged executable UI web assets; full Android/iOS release regression passes |

Files to modify are enumerated in [INVENTORY.md](INVENTORY.md); proposed new files should follow feature folders and XAML + .xaml.cs separation. Use feature partial names such as CozyApiFeed.cs, not extra dotted class filenames. Backend changes are limited to the requested PromptPay integration; existing contracts must remain compatible. Keep braces and run dotnet format on approved implementation changes.

## Release and rollback
Do not delete old journals on first launch. Version/import atomically and retain backup until successful reconciliation. Keep client post/session idempotency identifiers through upgrade. Test downgrade compatibility before choosing a rollback build: reverting a binary must not repost pending data. Rollback is a deployment procedure, not a permanent WebView fallback. Do not release partial migration as compliant.

## Risks and dependencies
The user approved the existing no-store media policy and native PromptPay QR checkout. iOS requires signing, Maps configuration and physical-device validation. Native typography, keyboard and sheet geometry can differ from HTML: reviewed per-platform screenshots are required, not an unverified claim of pixel identity. Shared Toolkit changes can regress Store commands. Removing JS can lose hidden state transitions; port from runtime sources, not mock screenshots alone. Build native automation before removing browser-only tests. Preserve backend integration fixtures and server authorization checks.

Review focus: service ownership, all six surfaces, durable data upgrade, no-store media, external checkout and measured platform parity. Implementation and device acceptance are tracked separately in the ledger.
