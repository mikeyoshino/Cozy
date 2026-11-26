# Dependency-ordered implementation tasks

Implementation authorized on 2026-11-25. Platform-only moderation confirmed.

Current progress - T01-T09 implemented and locally verified across API, PostgreSQL, RabbitMQ worker, browser and Android emulator. Production restore/load acceptance remains an operational deployment gate; see TEST-CASES and RUNBOOK.

| Task | Depends on | Features | Deliverable and acceptance criteria |
|---|---|---|---|
| T01 | — | All | Resolve SPEC decisions, inspect identity/profile/deployment and approve UI entry points, moderation authority and compatibility policy. Every decision recorded before dependent code. |
| T02 | T01 | F02 | Media/post persistence, local private storage, upload session/stream/complete/status/cancel APIs. Ownership, limits, idempotency and partial-write recovery pass. |
| T03 | T02 | F02,F12 | Worker, outbox, RabbitMQ, variants, publication gate, cleanup and safe delivery. Duplicate/crash/restart tests pass and pending assets are inaccessible publicly. |
| T04 | T01,T03 | F01,F03,F11 | Cursor feed, detail, venue search, authorized search/modes and legacy adapter. Stable pagination and access predicates pass; real venue navigation works. |
| T05 | T04 | F04–F08 | Handles/mentions, comments/replies, reactions, saves, hides, mutes, profiles/follows. Unique relationships, server counts, retry and target-access tests pass. |
| T06 | T05 | F09,F10 | Notification outbox/read state and reports/moderation APIs. Deduplicated notifications, atomic report/hide, cutoff read-all, authorization and audit verified. |
| T07 | T03–T06 | F01–F12 | Mobile mock implementation with localization, recovery, incremental updates and accessible sheets. Every enabled action maps to API and screen state; screenshot comparison approved. |
| T08 | T06 | F10 | Implemented management post/report/media views using shared Cozy components. Permission matrix, filters, paging, stale-version handling and audit verified. |
| T09 | T07,T08 | All | End-to-end, security, concurrency, performance, migration and restore verification. Update documents with implemented contracts, measured results, limitations and deployment commands. |

T07 may build reusable visual primitives after T01 while integration waits for APIs. Do not mark prototype-only actions implemented without a production entry point. Do not enable moderation until platform permissions and reviewer provisioning are approved.

## Implemented task traceability

| Task | Implementation evidence |
|---|---|
| T01 | User authorization + platform-admin-only decision; SPEC scope decisions |
| T02 | MediaService, MediaController, MediaAsset, LocalFileStorage, upload request keys, migrations |
| T03 | Cozy.Workers.Media, ImageProcessor, confirmed RabbitMQ outbox, lease fencing, PurgedAt cleanup; HTTP and recovery drills |
| T04 | FeedV2Controller, FeedQueryService, FeedPostPaging; query/viewer-bound SQL keysets; legacy v1 visibility fix |
| T05 | FeedCommentService, FeedRelationshipService, DTO projections; concurrent relation/idempotency integration tests |
| T06 | FeedNotificationService, FeedModerationService, versioned moderation/audit; notification snapshot regression |
| T07 | Native FeedPage and FeedCard, FeedTimeline, FeedDraftStore, FeedPhotoPicker and FeedStrings. The current Android run is documented in [device verification](../mobile-native-migration/DEVICE-VERIFICATION.md). Browser results in TEST-CASES cover the historical WebView. |
| T08 | Admin Razor/code-behind, AdminResource localization, platform sessions, same-origin private media preview; actual Chromium flows |
| T09 | Repeatable tests/integration and tests/visual scripts; API and mobile test runners; RUNBOOK and verification evidence |

Production follow-up: restore drill against deployed backups, representative-device/load baselines, monitoring/alert routing, shared session/Data Protection configuration for multiple instances. Product extensions excluded from this mock remain explicit in SPEC (editable handles, group access, external push, venue-authored posts, S3/CDN).

