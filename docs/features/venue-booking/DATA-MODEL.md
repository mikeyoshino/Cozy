# Booking data model and commit boundaries

The physical schema is defined in [VenueBookingNights](../../../src/server/Cozy.Infrastructure/Persistence/Migrations/20261124164538_VenueBookingNights.cs). The names in the design table below include logical aggregates. [Contracts](API.md) · [Rollout](PLAN.md).

## Storage mapping

| Aggregate | PostgreSQL representation |
|---|---|
| Venue configuration and sale night | `venue_booking_settings`, `booking_date_exceptions`, `booking_nights`; versioned settings, dated override and pinned publication. |
| Floor and allocation | `venue_physical_tables`, `venue_floor_revisions`, `table_sessions`, `inventory_generation_receipts`. A filtered unique index on venue, physical table and service date enforces the nightly allocation. |
| Booking and payment | `promotion_reservations`, `booking_lines`, `booking_payment_attempts`, provider receipts and `payment_case_resolutions`. Each ticket line stores its issued order ID. Each exception receipt can have one resolution. |
| Arrival | Group redemptions and individual ticket state record admission. [RecordScopedAdmissions](../../../src/server/Cozy.Infrastructure/Persistence/Migrations/20261124165709_RecordScopedAdmissions.cs) adds `booking_admission_receipts` keyed by actor, operation and request key, bound to venue, target and night. Ticket state and owner take part in optimistic concurrency with marketplace transfers. |

The migration adds object and table identities to saved layouts and snapshots each existing version. Old sales and ticket orders retain their original records. The view `booking_inventory_mapping_review` lists each legacy session with its candidate count and reason. Even a single matching label needs a review of the old commercial terms before a nightly deposit inventory is created. Publication is explicit. Post-commit venue notifications cover settings, exceptions, published nights and stock changes.

## Entity responsibilities

| Entity / current key or relationship | Proposed persistence |
|---|---|
| Venue, gigs, artists, ticket types | Venue timezone drives service date. Keep gig.Date, UTC start/end and cancellation status. Add tier zone, max-per-booking, sale window and optimistic version. Preserve Sold counter shared by legacy and new flows. |
| venue_floor_plans keyed by (venue_id,id), TablesJson and Version | Add venue-scoped physical tables with immutable UUID, display code and retirement flag. Keep editor JSON; saved immutable revisions contain object IDs, table IDs, positions, labels and furniture. A published service night pins one revision. Renaming or moving a table preserves its identity. |
| New venue_booking_settings / booking_date_exceptions / booking_nights | One versioned rule set per venue, exceptions unique (venue,date), published night unique (venue,serviceDate). Include effective hours, cutoff, selected plan revision and policy version. Retain historical policy text/version or snapshot it with each reservation. |
| table_sessions, unique (venue_id,table_code,starts_at), Version | Extend with physicalTableId, serviceDate, planRevisionId and money/arrival rules. Confirmed Q1 requires a unique (venue_id,physical_table_id,service_date) for new-format sessions. Arrival time and deal ID are booking attributes and do not participate in that key. Keep starts/ends and existing overlap checks. Stage/bar/entry have no session. Publish future sessions without a gig where appropriate. |
| promotion_templates, live_offers, JSON terms and quotas | Extend terms with pricing basis, inclusions, eligible physical tables, max party and arrival cutoff. Store a versioned projection per sale. Validate claim window against purchase instant, usage window against selected session/arrival. |
| promotion_reservations, owner/requestKey unique, optional inventory/deal/type FKs | Reuse as booking header. Add serviceDate, zone, public reference (unique), product kind, party size, arrival instant, booking name, policy/version/consent, quoted price version, failure reason, immutable venue/table/event/price snapshots. Add line records (bookingId,lineId), type, source ID, qty, unit amount, inclusions. A regular/deal table uses exactly one session, tickets use one or more unique type lines. |
| ticket_orders → tickets (one ticket type per order); booking_benefits and redemptions | For multi-tier tickets create one order per booking line with explicit unique bookingLineId and a quantity of issued tickets. Keep original single-tier booking-ID/order-ID association for older sales. New child orders do not share the header requestKey. Owner ticket reads join on explicit order links and filter current ticket owner/status, including transferred or void tickets. Table admission uses a group entitlement; an included platter may be shown as a package inclusion under Q6. |
| provider_receipts (provider event ID, transaction ID, reservation FK), reservation.CheckoutUrl | Add payment_attempt with unique merchant/booking reference, expected amount, currency, merchant recipient and state. Store provider event identity scoped to provider if more than one adapter is used. Add durable case/resolution rows with reason, expected vs actual, references and version. Preserve all event receipts including anomalies. |
| New booking_arrivals; venue-scoped staff roles and club audit | Unique booking ID for group arrival; record actor/time/source. Redemption of the group pass and manual group arrival reference this same record. Ticket codes remain individually consumable. Financial actions and stock/settings edits create venue audit entries in the same write. |

[EF commerce constraints](../../../src/server/Cozy.Infrastructure/Features/Promotions/CommerceConfiguration.cs) · [Existing floor storage](../../../src/server/Cozy.Infrastructure/Features/Venues/VenueFloorPlan.cs) · [Ticket model](../../../src/server/Cozy.Domain/Features/Ticketing/Ticket.cs)

```mermaid
erDiagram
    VENUE ||--o{ SERVICE_NIGHT : publishes
    VENUE ||--o{ PHYSICAL_TABLE : owns
    FLOOR_REVISION o|--o{ SERVICE_NIGHT : supplies_layout
    SERVICE_NIGHT ||--o{ TABLE_SESSION : sells
    PHYSICAL_TABLE ||--o{ TABLE_SESSION : identifies
    TABLE_SESSION o|--o{ BOOKING : allocation_history
    LIVE_OFFER o|--o{ BOOKING : accepted_terms
    BOOKING ||--|{ BOOKING_LINE : prices
    BOOKING_LINE ||--o| TICKET_ORDER : fulfills
    TICKET_ORDER ||--o{ TICKET : issues
    BOOKING ||--o| PAYMENT_ATTEMPT : charges
    BOOKING ||--o{ PROVIDER_RECEIPT : receives
    BOOKING ||--o| BOOKING_ARRIVAL : admits_group
```

Multiple historical booking rows may reference a session. The existing filtered unique index on inventory_id for Held and Confirmed enforces one live allocation. Wall-clock expiry alone does not remove a row from this index; transition expired rows within the write transaction before allocating. For new rows constrain party/table vs ticket fields by product kind, names after checkout, positive line quantities, currency and dates. Enforce 0 ≤ deposit ≤ basisAmount, fee ≥ 0, and accounting equations in [API](API.md). Index sessions by venue/serviceDate, bookings by venue/serviceDate/arrival/id and owner/created/id. Use composite venue keys or equivalent checked FKs to prevent cross-venue plan, gig and table associations. Use version tokens on editable records.

## Transactions

An unpublished service night can own prepared sessions. B03 publication pins a revision when enabling table sales. Ticket-only publication has a nullable revision and can show an empty Tables tab. With seats still available before a sale opens, the projection uses Upcoming/nextSaleAt; temporary prohibitions use SalesPaused. Store sale windows and policy versions sufficient to distinguish both from exhausted capacity.

The inventory migration also installs a PostgreSQL GiST exclusion constraint on overlapping table windows. Preserve this cross-writer protection when introducing physical IDs. The existing venue notification migration already covers sessions, holds, ticket stock and offers; extend coverage for published nights, settings and eligible plan revisions. [Inventory migration](../../../src/server/Cozy.Infrastructure/Persistence/Migrations/20261123155531_AddCalendarAndBookingInventory.cs) · [Notification triggers](../../../src/server/Cozy.Infrastructure/Persistence/Migrations/20261124120000_NotifyVenueChanges.cs)

| Operation | Order and invariants |
|---|---|
| Publish night / bulk generate | Validate all ownership and versions. Preview is read-only. Lock venue; apply defaults, exceptions and plan revision. Commit one service night atomically. Record results per night under the batch key so retry resumes remaining nights. Same batch key/different canonical payload conflicts. Never overwrite existing allocations. Publish invalidations after commit. |
| A05 hold | Authenticate; validate intent; enter existing UnitOfWork transaction and venue lock. Expire stale allocations. Recover matching owner/requestKey first; mismatch conflicts. Re-read settings, saleable products, quota, party, arrival, policy and price. Reserve all ticket types in stable ID order or one inventory session plus eligible deal allowance. Insert header, lines and price snapshot together. On any failure roll back every reservation/counter. A uniqueness race must replay only an identical intent. |
| A06 checkout | Under lock verify ownership, window, name/terms and Held state; record one durable checkout intent before leaving the transaction. Call provider outside DB locks with booking reference. Recover against that reference after a crash/timeout. In a separate transaction store the URL/result only while applicable. A callback may win this race. Zero amount follows the existing server-side zero-pay path and exactly-once fulfillment. |
| A07 verified settlement | Authenticate raw event before parsing trusted fields. Lock venue and provider transaction in the same order on every path. Deduplicate event identity and economic capture separately. Under one commit record receipt, verify amount/currency/recipient and active rights, confirm booking and create benefit or all ticket orders/codes. Send invalidation only after commit. A duplicate event has no additional effect. Late or mismatched money creates a case and does not reclaim stock. |
| Release, expiry and cancellation | Use the same venue lock as staff schedule changes, payments and sales. Release counters only on the first Held → terminal transition; count deals using live reservations. User release forbidden once checkout starts; expiry still runs with in-flight payment. Cancellation stops new sales and queues affected confirmed bookings for staff follow-up; refund rules require Q3. |
| Arrival and resolution | Verify correct venue, date/use window, permission, confirmation, unused entitlement. Atomic conditional write/unique index on first consumption; repeat returns original result. Manual group admission and group scans cannot both count a second party. Case resolution checks version, actor/key and evidence; logging a verified external disposition cannot issue a pass or debit money. |

## Migration and compatibility invariants

1. Add nullable columns/tables and new permissions before producers. Keep old snapshots and UIs readable. Introduce a discriminator for legacy single-price bookings. Historical paid THB 2,000 remains paid THB 2,000 with zero newly calculated onsite balance.
2. Each object in an old layout receives an ID, and each sellable table receives a physical ID. Across old layouts a repeated code remains a separate candidate for review. Generation rejects an unsafe collision with legacy stock on that service night. Existing sales keep the receipt, price, time window and admission they had before migration.
3. Backfill explicit line/order links only from verifiable IDs. Never infer historical ownership or admission from a matching name, price, buyer, or ticket type. Unknown consent/arrival/guest counts remain null. Reconcile totals and active allocations before enabling writes.
4. Keep old clients on the old contract for legacy products. Exclude deposit-only/package-only sessions and their offers from legacy public catalogs and reject legacy write attempts on those sessions. Maintain shared locking, ticket stock, request-key conflict checks and issued-order replay across both routes. Rollback disables new sales and preserves in-flight checkout, callback, expiry and customer reads.
