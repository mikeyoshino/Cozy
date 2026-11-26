> The customer Feed, Radar, booking screens and startup animation now use native MAUI. The Android emulator run covers the flows listed in the [device verification record](../mobile-native-migration/DEVICE-VERIFICATION.md). iOS and real Stripe settlement still require verification. See the [native architecture](../mobile-native-migration/ARCHITECTURE.md).


# Advance venue booking implementation plan

Club staff upload a booking banner in Studio under Rules. Both APIs use the same filesystem image store as the artist catalog. For hosts on separate machines or containers, mount the same persistent media volume and configure `ArtistMedia__Root` on each API. The booking settings keep the image path. The customer API returns a public URL that Android can load from the venue sheet and date page.

**Implementation delivered.** The customer API, Club API, Android application and Blazor Studio share the PostgreSQL reservation writer. The architecture below records the design and release gates. The selected payment provider is Stripe.

**Stack** · .NET MAUI Android, separate ASP.NET Core customer and Club hosts, Blazor Web App, shared C# contracts, EF Core/PostgreSQL, SignalR and the existing provider abstraction. [Requirements](SPEC.md) · [Task dependencies](TASKS.md) · [Verification](TEST-CASES.md).

## Stripe configuration and pilot

On the customer API, set `BookingPayments__Provider=Stripe`, `BookingPayments__Stripe__SecretKey`, `BookingPayments__Stripe__WebhookSecret` and `BookingPayments__Stripe__PublicBaseUrl`. Use a public HTTPS base URL and supply secrets from the deployment secret store. Configure the Stripe snapshot webhook at `/api/v1/payments/bookings/callback` for `checkout.session.completed`, `checkout.session.async_payment_succeeded`, `checkout.session.async_payment_failed` and `checkout.session.expired`. Use Stripe test mode for the first external checkout. Merchant charges go to the configured Stripe account. The venue ID tags its internal ledger.

Apply the reviewed migration, inspect `booking_inventory_mapping_review`, enable venue permissions, save a floor and rules, generate inventory and publish one trial night. Confirm the customer's pass, provider transaction, staff balance and duplicate admission handling. To pause new sales, unpublish affected service nights and keep callbacks, expiry and owner reads running for outstanding bookings.

## Reproduce the local journey

1. Point both API hosts at the same development PostgreSQL database using `ConnectionStrings__Cozy`. From the repository root run `dotnet ef database update --project src/server/Cozy.Infrastructure --startup-project src/server/Cozy.Api`. Run the customer API, Club API and Club Web with their development launch settings. Set `ClubApi__BaseUrl` on Club Web if using different ports.
2. In Studio, register or sign in, open Staff and grant the roles that need booking settings, inventory, nightly roster, group arrival and payment support. Save a floor containing a physical table. Set terms and open the selected weekday in Rules and Hours.
3. Open Night Sales, choose that future date, set a minimum spend of THB 2,000 and a deposit of THB 600. Preview and generate inventory. In the publication form select the same date, enable Tables and publish.
4. On the Android emulator, open Radar, select that venue, choose the published date and table, review the THB 600 deposit and THB 1,400 balance, enter a booking name and accept the venue terms. An Android build can use `-p:CozyApiBaseUrl=http://10.0.2.2:5182` for an alternate local customer API. The default emulator port is 5080.
5. Use Development payments for a local settlement or configure Stripe test mode using the settings above. The owned pass and Studio roster should show the same reference, service night, paid amount and balance. A second account selecting another arrival time for the same table must see it unavailable.

## Architecture decisions

| Decision | Rationale and tradeoff |
|---|---|
| Build calendar and options reads around venue + service date, keeping the current schedule endpoint for the lineup. | Stitching the three existing catalogs in Android would fetch products across nights, omit occupied floor objects and duplicate eligibility in each client. Server-side reads offer bounded payloads and one date model. A05 independently rechecks saleability. |
| Evolve the existing commerce writer, repository and unit of work. | A separate booking database or second hold service would introduce competing ticket counters, expiry jobs and callback owners. Keep one allocation authority. Place additional behavior in readable feature files. |
| Separate durable physical table identity from dated inventory. Pin a floor revision to a night. | Furniture geometry can change without orphaning paid bookings. The cost is a one-time mapping exercise for earlier layouts and table codes. |
| Preserve the existing booking header and attach line items. | The single ticket-type order stays valid. A mixed purchase requires explicit per-line fulfillment and ownership queries, while still having one checkout and receipt. |
| Keep payment state, reservation state and arrival separate. | A pending redirect can coexist with a held reservation; a settled pass can later be checked in. Amount mismatches create finance cases without granting admission. |
| Use a service-night snapshot and venue-scoped invalidation. | Reuse existing SignalR delivery, coalescing and reconnect reconciliation. Event delivery may be delayed, so stock and payment correctness must hold even if the hub is offline. |
| Follow current role bit conventions. | New permissions append after assigned indices. Existing named groups can express read-any policies. Exact permission checks remain venue-scoped; no inline combinations of role names. |

## File and component boundaries

| Delivery area | Existing entry points / proposed impact |
|---|---|
| Contracts and domain | Extend [CommerceModels](../../../src/server/Cozy.Contracts/Features/Promotions/CommerceModels.cs), [FloorPlanDetails](../../../src/server/Cozy.Contracts/Club/FloorPlanDetails.cs) and ClubPermission. Add date-specific read DTOs, selection/price/line DTOs and validators beside the relevant feature. Keep shared error codes and mapping in DTOs where the project uses DTO mapping. |
| Database and commerce | Extend commerce entities/configurations, [CommerceRepository](../../../src/server/Cozy.Infrastructure/Persistence/Repositories/CommerceRepository.cs), IUnitOfWork/ITransactionLocks and existing CommerceService booking, reporting and regular-ticket methods. Add reviewable EF migrations and a migration/backfill report. |
| Customer endpoints | Extend [BookingsController](../../../src/server/Cozy.Api/Features/Bookings/BookingsController.cs), GetVenue and GetVenueSchedule boundaries. Add calendar/options queries. Reuse IBookingPaymentProvider, expiry worker and VenueHub. |
| Club endpoints | Extend [CommerceController](../../../src/server/Cozy.Club.Api/Features/Promotions/CommerceController.cs), [FloorPlansController](../../../src/server/Cozy.Club.Api/Features/Venues/FloorPlansController.cs) and a dedicated booking operations controller for night roster/arrival/finance. Reuse membership, audit and redemption services. |
| Android | Extend ICozyApi/CozyApi, Radar venue details, BookingsPage, ReservationDraft and PendingHoldStore. Factor date selection, product choices, review and pass into feature views/viewmodels with a single selected venue/date state. Reuse lifecycle-aware venue subscriptions and browser checkout. |
| Club Web | Wire BookingRules and OpeningHours to APIs; extend FloorPlanEditor and InventoryEditor. Add ticket tiers, night publication, booking roster and payment cases. Reuse Cozy inputs, date/time controls, modal, table, pagination and existing localization. |
| Tests | Extend existing commerce concurrency/payment/retry fixtures and mobile draft tests; cover host authorization and serialized contract compatibility at HTTP boundaries. Use two PostgreSQL connections for races. See [test cases](TEST-CASES.md). |

Keep controller methods block-bodied with braces, English backend errors and localized UI copy. Use repository/unit-of-work access and separate Razor markup/code-behind. Keep partial implementation filenames free of decorative dots; use framework suffixes for Razor code-behind and scoped CSS. Apply dotnet format to touched C# during implementation.

## Delivery and operational dependencies

1. **Decisions and contracts** — Apply confirmed Q1 (one sale per physical table per service night). Resolve Q2–Q7 for each enabled product or record a staged scope. Confirm target database schema, representative legacy fixtures and staff bit assignments. Assign ownership for provider onboarding, venue data mapping and support procedures.
2. **Read path** — Add schema and mappings additively, then configure a pilot venue's hours, floor and sessions. Ship read-only calendar, lineup, options and Club preview. Compare preview with public options on the same night and capacity.
3. **Money path** — Deliver table hold, checkout, signed callback, recovery and roster for a single pilot venue. Wire the full table journey in both apps. Exercise expiry, concurrent holds, late receipts and repeat scans before enabling live money.
4. **Extended products** — Enable mixed tiers and configured packages after stock, pricing and fulfillment pass their contract tests. Validate existing regular-ticket purchase and promotion routes against shared stock. Tasks may be built before mobile integration; release toggles remain product-specific.
5. **Rollout** — Enable reads, then new writes per venue/product with server-enforced eligibility. First use development/sandbox payment receipts. Production needs approved provider, recipient mapping, secrets, webhook connectivity, recovery SLA and staff queue ownership. Abort new sales if observed duplicate capture, oversell or unresolved settlement inconsistency occurs. Continue owner reads/callbacks/expiry during rollback.

## Risks and release evidence

| Risk | Observable gate |
|---|---|
| Losing legacy bookings or treating old full-price sales as deposits | Compare counts, money and order/QR links before/after backfill. Owners can reopen old passes. Unmapped tables remain explicitly flagged. V14. |
| Service-day drift and wrong future deals | Prove quiet nights, cancelled gigs, multiple changes and post-midnight arrivals across timezones. V01,V02,V06,V12. |
| Venue lock contention or excessive mobile reads | Inspect query plans with realistic floor/date cardinality; measure p95 and lock waits. Avoid provider I/O during transactions. V15. |
| Disconnected app, repeated callbacks, event reordering | Test crash boundaries, late money and resume with a real DB and provider sandbox; checker compares captures and issued entitlements. V07–V10,V13. |
| Access leakage or inadvertent admissions | Test owner/venue filters, short permission strings, repeated group/manual scans, transferred tickets and staff revocation. V11,V16. |

[Verification scenarios and recorded results](TEST-CASES.md) cover the development migration, emulator-to-roster checkout, automated concurrency and local load test. Pilot owners still need merchant test-mode checkout over public HTTPS, staging-load evidence and an operational procedure for refunds and reconciliation.
