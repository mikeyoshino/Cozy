# Customer and Club API contracts

Both hosts use `/api/v1`. Paths in the Club table are relative to `/api/v1/club/venues/{venueId}` unless absolute. Types below use JSON property names. IDs are UUIDs, service dates ISO dates, instants ISO 8601 with offsets, amounts decimal THB with up to two fractional digits. Currency, eligibility, authority and final prices are server-controlled.

## Customer surface

| ID | Method and path | Access | Request → success data |
|---|---|---|---|
| A01 extend | GET /venues/{venueId} | Public active venue | Existing venue DTO plus coverImageUrl?, venueType, timeZoneId, displayHours. |
| A02 new | GET /venues/{venueId}/booking-calendar?from=&to= | Public | Inclusive local dates. Returns Calendar below. Default 14 days, max 31 per request, clamp at horizon and return nextFrom. A past-only/reversed range is invalid. |
| A03 existing | GET /venues/{venueId}/schedule?from=&to= | Public | Existing GetVenueScheduleResponse with dated gigs, cancellation messages, stage, artists, start/end and next-day flags. Apply public venue visibility when composing the booking page. Day-specific commercial data comes from A04. |
| A04 new | GET /venues/{venueId}/booking-options?serviceDate=&partySize= | Public | Required single night and optional party size for browsing. Returns Options below, including closed/unpublished reasons. Include all floor objects even when unavailable. |
| A05 extend | POST /bookings/holds | Customer | Legacy HoldInput continues. New selection → Held booking with authoritative money, terms, expiry, booking reference and serverNow. An exact replay also returns the latest state even if the hold expired. |
| A06 extend | POST /me/bookings/{id}/checkout | Owner | New bookings require bookingName, acceptedPolicyVersion and acceptedTerms=true. Old holds accept their original bodyless checkout. New native requests also send paymentMethod=PromptPay and paymentEmail. Booking returns payment state and paymentQrData when available. Existing hosted sessions may return a checkout URL. |
| A07 | POST /payments/bookings/callback | Provider signature | Stripe uses `Stripe-Signature` over the original bytes, with a 64 KiB request limit. Development simulator uses its own signature header. Duplicate events return the persisted outcome. The HTTPS GET /payments/bookings/return/{id} provides an Android link and carries no settlement authority. |
| A08 extend | GET /me/bookings and GET /me/bookings/{id} | Owner | Existing list shape (array) or single Booking enriched with line details and payment state. Preserve legacy fields. Bounded list query limit, before and beforeId optional for new mobile clients; stable order by createdAt and ID. |
| A09 new | POST /me/bookings/{id}/release | Owner | Empty body. Under lock release only a held booking with no started checkout. Return resulting Booking on repeat; 409 if processing/confirmed. |

Existing GET /venues/{venueId}/tables, /tickets and /offers and POST /ticketing/orders remain compatible on the customer host. They share underlying inventory with the new reads and holds; switching tabs never initiates a legacy purchase. Existing Club redemption and legacy ticket check-in routes remain available; B07 specifies the additional context required for tickets issued through this flow.

## Runtime contracts

The public reads use [BookingCatalog](../../../src/server/Cozy.Contracts/Features/Bookings/BookingCatalog.cs), staff setup uses [BookingSetup](../../../src/server/Cozy.Contracts/Features/Bookings/BookingSetup.cs), and operations use [BookingOperations](../../../src/server/Cozy.Contracts/Features/Bookings/BookingOperations.cs). Options include `policyText`, `partyLimit` and `holdMinutes`. New holds reject unknown fields and client-supplied totals. The receipt exposes `createdAt` for paging. Legacy enum properties retain the host's serializer convention. BookingProductKind, BookingPriceBasis and BookingDayState use string enum values.

Authenticated hold, checkout, release and regular ticket-order requests share a 20-attempt/minute limit per account per customer-API instance. When exhausted the response is HTTP 429, envelope code 105 and a Retry-After header. The provider callback has a separate signature boundary.

B08 accepts `open`, `resolved` or `all`. Supported dispositions are `RefundVerified` and `SettledExternally`. Evidence is a required external reference, maximum 160 characters. The case identifier is opaque and URL-safe. A resolution records evidence and audit information without performing a Stripe refund.

## Model definitions

* **Calendar** = venueId, timeZoneId, serviceToday, lastBookableDate, nextFrom?, days[]. Each day has serviceDate, state (Open, Closed, Unpublished, Upcoming, SalesPaused, SoldOut, Cutoff), nextSaleAt?, reason?, actCount, hasTables, hasTickets, hasDeals, startingPrice? {kind, amount, currency}. With zero saleable items use Published+exhausted → SoldOut; no published inventory → Unpublished; explicit closure and elapsed cutoff take precedence. Availability flags reflect saleability, not historical products.
* **Options** = venueId, serviceDate, timeZoneId, state, reason?, planRevisionId?, floorObjects[], tables[], events[], deals[], policyVersion. Floor object = objectId, kind, label, x, y, width, height, tableId?. Table option = tableId, sessionId?, code, zone, capacity, eligibility, reason?, arrivalInstants[], money?, selectionVersion?. Events group gigId, title, startsAt and tiers[] {ticketTypeId, name, zone, capacityRemaining, maxPerBooking, unitPrice, selectionVersion}. Deal includes dealId, sale/use windows, eligibleSessionIds, eligible arrivals, remaining, inclusions, maxPartySize and deal-specific money/version per eligible session. Supply opaque versions for selected terms/prices; unrelated sales should not invalidate an unchanged price. Always recheck stock at A05.
* **Money** = currency, basis (MinimumSpend, FixedPackage, Admission, LegacyFullPrice), basisAmount, deposit, fee, payNow, venueBalance. Deposit credited to minimum/package; payNow = deposit + fee, venueBalance = basisAmount − deposit. Tickets and historical full-price sales use payNow = basisAmount + fee, deposit = 0, venueBalance = 0. Distinguish amount due from amount actually captured. See Q3 for fee policy.
* **Booking** extends BookingItem with reference, serviceDate?, timeZoneId?, venueName, bookingName?, partySize?, arrivalAt?, gigId?, firstPerformanceAt?, productKind, lines[], money, paidAmount, policyVersion?, acceptedAt?, paymentState, statusReason?, arrivalState and entitlement status. Keep existing state and originalPrice/price semantics for historical orders; for new deposits price means amount due now. Never expose another user's name, checkout URL, payment evidence or QR.
* **Hold v2** requires requestKey, venueId, serviceDate, productKind and agreed selection versions. Table/Deal requires sessionId, partySize, arrivalAt, selectionVersion and dealId only for Deal. Tickets requires gigId and unique positive ticketLines[] with a tier version per line. Limit one event per purchase in this design. Disallow mixed product selections or supplying both legacy and v2 selectors. Server derives capacity, account, total and currency. Identical canonical payload (including arrival, party, versions and sorted lines) replays; same user/key with different intent returns conflict. A new intent needs a new key.

Example A05 table request (IDs illustrative):

```json
{
  "venueId": "d1000000-0000-4000-8000-000000000001",
  "requestKey": "d1000000-0000-4000-8000-000000000002",
  "serviceDate": "2026-11-27",
  "productKind": "Table",
  "sessionId": "d1000000-0000-4000-8000-000000000003",
  "partySize": 4,
  "arrivalAt": "2026-11-27T20:30:00+07:00",
  "selectionVersion": "table-8-policy-3"
}
```

Example Money returned on Review: `{"currency":"THB","basis":"MinimumSpend","basisAmount":2000,"deposit":600,"fee":0,"payNow":600,"venueBalance":1400}`. A06 body for a new hold: `{"bookingName":"Alex","acceptedPolicyVersion":3,"acceptedTerms":true}`. Persist the normalized first submission; repeated checkout with changed name/policy after start returns conflict. Booking ID is the stable payment-operation reference.

## Club surface

All rows require authenticated membership with permission at the route venue. All stated write request keys are scoped to actor + operation; generated ranges also have database uniqueness across actors.

| ID | Relative endpoints | Permission | Contract, checks and result |
|---|---|---|---|
| B01 | GET/PUT /booking-settings, PUT /booking-settings/with-cover, GET/PUT /booking-calendar/exceptions/{serviceDate} | BookingSettingsManage | Settings {version, weeklyHours[], horizonDays, cutoffMinutesBeforeClose, arrivalStepMinutes, holdMinutes, graceMinutes, partyLimit, policyText, policyVersion, coverImageUrl?}. Upload a JPG or PNG up to 5 MB as multipart fields `settings` (versioned JSON) and `image`. A01 returns the public image URL. Clear the cover through the JSON settings endpoint. Exception {date, closed, overrideHours?, reason, version}. Writes check the expected version and return the saved resource. Reopening a date requires an explicit override. |
| B02 extend | GET /floor-plans; PUT /floor-plans/{id} | InventoryManage | Extend FloorPlanDetails objects with stable objectId/tableId and optional paired displayWidth/displayHeight in the Studio 900 × 610 coordinate space; validate uniqueness, geometry, ownership and existing optimistic version. Return planRevisionId with the saved layout and expose it in list results. |
| B03 extend/new | GET /inventory?from=&to=; POST /inventory; PUT /inventory/{id}; POST /inventory/generate; GET/PUT /booking-nights/{serviceDate} | InventoryManage | Extend inventory with date, planRevisionId, tableId, money basis/deposit, sale window, allowed arrivals. Generate {requestKey, planRevisionId, from, to, weekdays[], tableDefaults[], preview}. Preview writes nothing; commit prepares sessions and returns created, skipped and conflicts per date/table. Publish separately as described below. |
| B04 extend/new | GET/POST /gigs/{gigId}/ticket-types; PUT /gigs/{gigId}/ticket-types/{id}; existing GET/POST /promotions, PUT /promotions/{id}, flash-deals lifecycle | InventoryManage for tiers, current PromotionsManage/flash-deal permissions for offers | Tier {name, zone, price, capacity, maxPerBooking, saleFrom, saleUntil, version}. Offer adds price basis, deposit, inclusions, party/arrival limits and eligible tables. Enforce gig/venue relationship, capacity ≥ allocated, and compatible sale/use windows. Return saved row/version. |
| B05 new | GET /bookings?serviceDate=&status=&q=&limit=&cursor= | BookingsView | Paged {items[], nextCursor?}; bounded page ≤100. Search name/reference/table server-side, stable ordering by arrival instant then booking ID; tickets use first performance for ordering. |
| B06 new | GET /bookings/{id} | BookingsView | Staff detail scoped to venue: reference, name, guest/lines, arrival, terms, paid/remaining and fulfillment; omit private customer/provider tokens. |
| B07 new + existing | POST /bookings/{id}/arrival; POST /redemptions/verify; POST /redemptions; new POST /ticketing/check-in | BookingsCheckIn for roster arrival; BenefitsVerify / BenefitsRedeem for existing operations (ticket check-in uses BenefitsRedeem) | Arrival {requestKey, serviceDate}. Scoped ticket scan {code, serviceDate, requestKey}: compare the selected venue/night to the ticket's gig and server use window before atomically consuming. Return arrivedAt and alreadyRecorded. Table manual arrival and group redemption share one admission record. A new booking’s group code also requires serviceDate in the BenefitCode body. Verifying a code is read-only. |
| B08 new | GET /payment-exceptions?cursor=&status=; GET /payment-exceptions/{id}; POST /payment-exceptions/{id}/resolutions | PaymentsReconcile | Return redacted case, expected/received amounts, reason, version and recorded disposition. Resolve {version, requestKey, disposition, evidenceRef, note}; response includes disposition and evidence. No autonomous transfer/refund through this endpoint. |

**Authorization migration.** BookingSettingsManage, BookingsView, BookingsCheckIn and PaymentsReconcile occupy indices 15–18. Never renumber existing indices or infer permission from role names. Short bitstrings read missing bits as false. Grant explicitly per venue after role review. Validate the venue of all supplied IDs independently of route binding. Customer reads of another person's booking and cross-tenant resource lookups should return 404; missing role permission on a known venue action returns 403.

## Validation, errors and events

* **Nightly inventory (Q1 confirmed).** A04 returns one session per physical table and service date for all eligible arrival times. A05 locks that same session for Tables and Deals. If another customer holds or has booked it, return 409 even when arrival times differ. B03 rejects a second session for the same physical table and night, including non-overlapping time windows.

* **Publish a night (B03).** PUT /booking-nights/{serviceDate} takes {version, published, planRevisionId?, enabledProducts[]}; GET returns those fields and effective hours. Generation prepares inventory without opening sales. Publishing validates venue rules, matching saleable product configuration and floor revision for table/deal-table sales. A ticket-only night may publish with no floor. An explicit closure supersedes publication. Unpublishing blocks new sales and preserves existing receipts/follow-up.
* **Upcoming sales (A02/A04).** Extend the day-state vocabulary with Upcoming and SalesPaused. An open, published night with stock and a future sale start shows Upcoming and nextSaleAt. A temporary restriction with no known opening shows SalesPaused with a reason. For mixed products a day with any currently bookable item stays Open; unavailable tabs expose their own reason. SoldOut denotes exhausted allocations. On reopening recheck all rules at hold time.
* **Scan compatibility (B07).** Android/Studio staff clients for this flow send the venue and service night at the door. The existing absolute POST /api/v1/club/ticketing/check-in accepts only a code; keep it for legacy tickets. For new-flow tickets that endpoint must require the scoped operation and reject consumption. Both paths share atomic ticket consumption, preventing a race across clients. Manual arrival also checks the expected service night; group QR redemption checks booking night, route venue and current use window.
* **Related existing routes.** The guest login return uses POST /api/v1/auth/otp/verify. Customer notification preferences and GET /api/v1/me/notifications remain available for the existing schedule-change inbox. They complement the authoritative booking detail read on resume.

* Reuse ApiResponse<T> {success, data, code?, message?, errors?} and existing API error middleware. Numeric codes remain the contract. Allocate stable booking reason codes for stock conflict, price/terms change, expired hold, checkout already started and duplicate key with different payload; map to localized UI keys. Return English technical messages and optional field arrays. Existing middleware/auth challenge behavior stays compatible.
* 400 malformed input or invalid provider message; 401 customer/staff sign-in required or unauthenticated webhook; 403 insufficient permission; 404 unknown/foreign resource; 409 stale version, concurrent stock conflict or changed policy; 422 invalid field combination/date/arrival/capacity; 503 unavailable provider. Distinguish a valid acknowledged callback routed to reconciliation from an invalid signature. No raw payload in public diagnostics.
* Validate party ≥1 within venue limit and capacity; valid future arrival from the selected session in venue time; eligible deal, per-account caps and sale/use windows; day inside published booking horizon. Trim and require name, maximum 60 characters; reject control characters. Reject repeated tier IDs, negative quantities, mixed currencies and client-supplied financial totals. Persist consent time on the server.
* Existing /hubs/venues Watch, VenueChanged and Resync invalidate public reads by venue. Subscribe only while visible; coalesce reads, update current day and retain valid selections. Extend post-commit triggers to new stock-affecting writes. Callback/status/QR details travel only through authenticated reads.
