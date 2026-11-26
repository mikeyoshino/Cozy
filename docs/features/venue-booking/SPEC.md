> The customer Feed, Radar, booking screens and startup animation now use native MAUI. The Android emulator run covers the flows listed in the [device verification record](../mobile-native-migration/DEVICE-VERIFICATION.md). iOS and real Stripe settlement still require verification. See the [native architecture](../mobile-native-migration/ARCHITECTURE.md).


# Advance venue booking

**Implemented feature · 25 November 2026.** Scope covers the customer Android app, customer API, venue staff Blazor Web App, Club API and shared PostgreSQL inventory. The product reference is `C:\Users\Admin\Downloads\cozy-booking-flow.html` (local, outside the repository). The examples below preserve the relevant behavior for readers without that file.

[User journeys](FLOW.md) · [Screens](UI.md) · [HTTP contracts](API.md) · [Data and transactions](DATA-MODEL.md) · [Architecture and rollout](PLAN.md) · [Work breakdown](TASKS.md) · [Verification scenarios](TEST-CASES.md)

## Architecture before the booking extension

| Area | Verified behavior and consequence |
|---|---|
| Venue and dates | Radar opens the venue and can navigate to BookingsPage. The public schedule accepts from/to, defaults to the venue service date through 30 days later, and includes published/cancelled gigs. An empty lineup says nothing about availability. Venue profile currently exposes name, address, coordinates and genre IDs. [Schedule handler](../../../src/server/Cozy.Application/Features/Gigs/GetVenueSchedule/GetVenueScheduleHandler.cs) · [Venue DTO](../../../src/server/Cozy.Contracts/Features/Venues/GetVenue/GetVenueQuery.cs) |
| Floor and inventory | Club saves versioned JSON layouts containing labelled cells, coordinates and furniture. Inventory already sells timed table sessions, including future ones, and rejects overlapping sessions for a venue/table code. Public tables return available rows across dates. There is no durable layout-object FK or public layout with disabled objects. [Layout](../../../src/server/Cozy.Contracts/Club/FloorPlanDetails.cs) · [Commerce service](../../../src/server/Cozy.Infrastructure/Features/Promotions/CommerceService.cs) · [Table reads](../../../src/server/Cozy.Infrastructure/Features/Promotions/CommerceServiceReporting.cs) |
| Prices and tickets | Current hold carries one inventory/deal/type selection. Table quantity is 1. A reservation has one payable price. Offers have distinct claim/use windows and quota. A mixed ticket basket, deposits, minimum spend and party size need explicit contracts. Ticket sales currently close on Mondays by purchase time in UTC. [Contracts](../../../src/server/Cozy.Contracts/Features/Promotions/CommerceModels.cs) · [Ticket domain](../../../src/server/Cozy.Domain/Features/Ticketing/Ticket.cs) |
| Payments | Ten-minute hold, expiry worker, owner reads, idempotent requests, signed payment verification, reconciliation, benefit and ticket issuance already exist. Outside Development the registered provider returns unavailable. [Customer routes](../../../src/server/Cozy.Api/Features/Bookings/BookingsController.cs) · [Lifecycle](../../../src/server/Cozy.Infrastructure/Features/Promotions/CommerceServiceBookings.cs) · [Provider wiring](../../../src/server/Cozy.Api/Program.cs) |
| Club and Android | Club has inventory, promotions, flash deals, redemptions, reports and a floor editor. Hours/rules pages currently show sample values. Android persists uncertain hold attempts and presents a native PromptPay QR for new checkout. Existing hosted sessions remain recoverable. SignalR currently invalidates venue data. [Rules UI](../../../src/web/Cozy.Club.Web/Components/Pages/Settings/BookingRules.razor) · [Mobile booking screen](../../../src/mobile/Cozy.User.App/Features/Bookings/BookingsPage.xaml.cs) · [Club routes](../../../src/server/Cozy.Club.Api/Features/Promotions/CommerceController.cs) |

## Requirements and traceability

**C** denotes a requested outcome or a behavior demonstrated by the mock. **P** denotes a proposed production rule awaiting review. Numeric sample prices and dates are fixtures. The baseline above predates the implementation. The implemented defaults and release dependencies are recorded below. Screen, endpoint, task and test IDs are defined in their respective documents.

| ID | Origin | Observable requirement | Screens | APIs | Tasks | Tests |
|---|---|---|---|---|---|---|
| R01 | C | Enter from Radar, browse later service nights on the venue and selection screens, preserve the chosen date through the pass. A night without a gig can sell tables. | U01–U03 | A01–A04 | T03,T04,T09 | V01,V02,V12 |
| R02 | C | Each physical table can be sold once per venue service night. Every arrival choice and eligible table deal shares that table’s nightly inventory. Show floor, capacity and arrival choices. Changing day or party invalidates incompatible choices. | U03,U04,U09 | A04,A05,B02,B03 | T02,T04,T05,T09 | V03,V04,V07,V12 |
| R03 | C | Show minimum spend or package total, deposit credited, booking fee, pay now and venue balance separately. Tickets are paid in full. | U04–U07 | A04–A08 | T05,T06,T07,T09 | V04,V05,V10 |
| R04 | C | Purchase multiple standing-ticket tiers in one payment. Each admission gets one entry right. Tables include party admission under their terms. | U04,U07,U11 | A04–A08,B04,B07 | T06,T07,T10 | V05,V08,V16 |
| R05 | C | Choose a deal then an eligible table. Show early-arrival deadline, inclusions, remaining quota and package balance. | U04,U05,U09 | A04,A05,B03,B04 | T04,T05,T06 | V04,V06 |
| R06 | C/P | Review the immutable price, enter booking name, accept actual venue conditions and pay. Guest browsing, authentication before hold and hold creation on Review are proposed. | U05,U06 | A05–A07,A09 | T05,T07,T09 | V07,V09,V13 |
| R07 | C | Confirmation and My Bookings survive restart. Show reference, night, arrival or first performance, guests or ticket quantities and verified entitlement. | U06–U08 | A07,A08 | T07,T09 | V08,V10,V13 |
| R08 | P | Venue-scoped staff configure recurring hours, closures, booking horizon, effective floor, sessions, ticket tiers and offer rules. | U09,U10 | B01–B04 | T02,T03,T06,T08 | V01,V03,V06,V11 |
| R09 | P | Staff find paid bookings for a night, record arrival, verify/redeem entitlements, and review payment exceptions with separate permissions. | U11,U12 | B05–B08 | T07,T10 | V08,V11,V16 |
| R10 | P | Shared inventory, database locks and idempotent writes protect concurrent claims across all sales paths. SignalR updates the visible selection. | U03–U08,U11 | A04–A09,B07 | T05,T06,T07,T09 | V05,V07–V10,V13 |
| R11 | P | Scope prices, PII and staff access correctly; preserve historical orders and old clients. | U05–U12 | A05–A09,B01–B08 | T01,T02,T07,T10,T11 | V09–V11,V14 |
| R12 | P | Ship accessible, localized screens with bounded reads, usable recovery, observable latency and auditable inventory/payment transitions. | U01–U12 | A01–A09,B01–B08 | T04,T08–T11 | V12–V16 |

## Business examples

* MOON Bar, 24 Nov 2026 has three artists and two deals. On 25 Nov the restaurant can still sell tables with no performance or ticket. On 27 Nov the lineup differs. Include intervening calendar dates, even closed or unpublished dates. Display prices for the selected night only.
* A four-seat table with THB 2,000 minimum and THB 600 deposit leaves a THB 1,400 minimum balance. A fixed THB 2,400 sharing package with THB 600 deposit leaves a THB 1,800 package balance. Extra spend may be collected onsite. The app records the obligation; POS settlement is outside this flow.
* Early-night deal admits up to four, requires arrival by 20:30, minimum THB 1,600, deposit THB 400. Two general admissions at THB 500 plus one front-stage at THB 750 cost THB 1,750. A single checkout contains either a table, a table with one deal, or ticket lines for the same performance.
* The mock confirms locally after demo consent. The requested production equivalent is authenticated hold, accepted terms, verified payment, then a durable pass. Bookmark, discovery, personal profile editing and rebuilding Radar are separate features.

## Non-functional acceptance targets proposed for review

* Prevent oversell and duplicate financial fulfillment across concurrent processes, retries, reconnects and crashes. Store amounts in THB decimal precision and time instants in UTC. Never reconstruct agreed charges from mutable catalog data.
* Serve public reads with bounded page size and indexed venue/date queries. Proposed staging targets are p95 calendar under 500 ms for 14 days and options under 800 ms for 100 floor objects at 50 concurrent readers, excluding client network. Benchmark on recorded hardware before accepting targets.
* Enforce booking ownership and venue membership in the API. Public events contain venue IDs only. Keep raw payment credentials, QR secrets, booking names and payment URLs out of logs. Measure read latency, hold conflicts/expiry, webhook lag, reconciliation backlog and issue failures.
* Default Thai UI with localization keys and English fallback. Support TalkBack, scalable text, keyboard-operated Studio forms, visible focus and non-color status labels. Keep current Radar pan, selection and return behavior.

## Confirmed decision

**Q1 · Confirmed by the product owner.** One physical table can be reserved by one party per service night. If T01 is confirmed for Friday at 19:00, it is unavailable for Friday at 20:30, including through a deal. Saturday has its own inventory. An unpaid hold temporarily blocks the same nightly allocation until released or expired.

## Decisions requested

| ID | Proposed default | Owner and consequence |
|---|---|---|
| Q2 | Use venue timezone and existing 04:00 service-day boundary, 30 calendar days including tonight, batches of 14; tenant-configurable horizon. | Product/operations. Decide rules for venues open through 04:00, cutoff, walk-ins and grace. Gates T03. |
| Q3 | THB, zero fee initially, fixed deposit per table/package, pay remainder onsite, no automatic refunds or no-show release. | Commercial owner. Confirm fees, rounding, refund policy, guarantee and how cancelled paid bookings are handled. Gates T05/T07. |
| Q4 | The approved native flow uses Stripe PromptPay in THB on the configured merchant account. Existing hosted checkout sessions remain compatible. The signed webhook settles the booking. | Operations must supply the merchant secrets, verify the public HTTPS endpoint and reconcile a Stripe test-mode payment before live sales. Per-venue payouts would require a separate merchant settlement decision. |
| Q5 | Keep existing Monday purchase restriction until an explicit policy change; separately configure sale windows and per-tier limits. | Ticketing owner. Decide global rule, per-night admission vs per-gig, standing caps and shared fire capacity across products. Gates T06. |
| Q6 | One scannable table-party pass admits the booked group together; one ticket per standing admission. One party size bound per venue, example 1–6. | Front desk. Split arrivals, individual package codes and consumable extras need finer entitlement tracking. Gates T06/T10. |
| Q7 | Owner manages settings/finance, manager operates stock, front desk reads and checks in. Guest name only, access by venue, audited exception handling. | Operations/privacy. Confirm role grants, retention, reconciliation authority and payment support procedure. Gates T01/T10. |

## Delivered behavior

A venue can configure its weekly hours, closures, terms and deposit inventory, then publish individual service nights. A customer can select a future night from Radar, reserve a physical table or an eligible deal, or buy multiple ticket tiers for one event. The same physical table has a single allocation per venue and night. Payment, admission and financial reconciliation have separate permissions and lifecycles. Stripe credentials belong on the customer API.

The Studio role editor exposes the four appended booking permissions. Existing short role masks keep their previous grants. Venue staff with staff-management permission can enable the appropriate bits in Studio. Financial exceptions record an externally verified outcome. Live merchant activation, payout policy, staging performance and device accessibility acceptance remain release activities. See [delivery and verification](TEST-CASES.md). The default grace period is a venue policy setting. Door operations enforce the stored admission window. Late arrival does not automatically release a paid table.
