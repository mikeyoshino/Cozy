> The customer Feed, Radar, booking screens and startup animation now use native MAUI. The Android emulator run covers the flows listed in the [device verification record](../mobile-native-migration/DEVICE-VERIFICATION.md). iOS and real Stripe settlement still require verification. See the [native architecture](../mobile-native-migration/ARCHITECTURE.md).


# Booking journeys and state

[Requirements and open decisions](SPEC.md) · [Screen details](UI.md) · [Endpoints](API.md). The date in the journey is the venue's service date. Times, prices, rules and capacity come from the server.

## Journey A · Friday table from Radar

1. U01 preserves the user's camera, selected venue and filter. Open U02 with the venue ID. Load A01 and A02, then A03 for the selected night.
2. Slide from tonight to Friday 27 Nov on U02. U02 displays the venue banner and updates the price and artists for Friday. U03 and its product tabs show Friday as read-only context. To choose a different night, go back to U02. A04 supplies the published floor, table sessions, eligible times, deals and tiers. Changing the date clears selections, old terms acceptance and arrival. The client discards obsolete reads.
3. In U04 select four guests, T01 and 20:30. The arrival time is the guest’s expected check-in. A hold for 20:30 also blocks T01 at 19:00 that night across Tables and Deals. On Review, sign in if needed, resume the same venue/date selection and revalidate. Persist a request key tied to this user and selection before A05. A successful hold reserves the session; its server deadline drives the countdown.
4. U05 shows deposit THB 600, minimum balance THB 1,400, agreed terms and booking name. Submit A06. For new checkout U05 also collects the payment email. U06 displays the PromptPay QR while the hold is valid, or the confirmed pass when the server confirms the booking.
5. The provider calls A07. A08, fetched on return/resume, supplies the authoritative state. U07 displays the pass only on confirmation; U08 can reopen it days later. Staff load Friday in U11 using B05, inspect B06, record arrival or scan using B07.
6. If back is pressed before checkout, retain the live hold while merely viewing Review. To edit/select another product or date, release via A09; reacquire with a fresh key. After payment has started use U06 and status recovery before offering another attempt.

```mermaid
sequenceDiagram
    actor Guest
    participant App as Android
    participant API as Customer API
    participant DB as PostgreSQL
    participant PSP as Payment provider
    Guest->>App: Choose night, party and table
    App->>API: A02 calendar, A03 lineup, A04 options
    Guest->>App: Review
    App->>API: A05 authenticated hold with persisted key
    API->>DB: Lock venue, expire, reprice, reserve, commit
    API-->>App: Hold, breakdown, terms version, expiresAt
    Guest->>App: Submit name and accept terms
    App->>API: A06 checkout
    API->>DB: Claim checkout attempt and commit
    API->>PSP: Start or recover using booking reference
    API-->>App: PromptPay QR or current booking status
    PSP->>API: A07 signed payment event
    API->>DB: Verify, deduplicate, settle and issue in one commit
    App->>API: A08 on resume or retry
    API-->>App: Confirmed pass or pending/exception
```

## Journey B · Tickets and deals

* U04 Tickets uses event and tier stock for the selected night. Add two general and one front-stage ticket for one event; guest counter and arrival picker disappear. A05 locks all lines or none. A06 charges once. A08 shows three separate admission codes; B07 checks each in once. When no ticketed gig is available, “Explore tables” retains the date.
* U04 Deals lists only offers claimable now for the selected service window. Choose Early Night then an eligible four-seat table; 20:30 is the last eligible arrival. A05 consumes the same table used by regular bookings plus the deal allowance. The sharing package has a fixed total and describes admissions and food. A booking keeps its terms when the catalog changes.
* On a quiet night show resident playlist/no announced performance. Check table availability independently. When all three products are unavailable, show the reason and next date control. An unpublished future date is distinct from a sold-out published night.

## Journey C · Store publishes and welcomes guests

```mermaid
sequenceDiagram
    actor Manager
    participant Club as Club Web / Club API
    participant DB as Shared database
    participant Public as Customer API / VenueHub
    participant App as Radar / booking screen
    actor Desk
    Manager->>Club: B01 hours, exception dates, rules
    Manager->>Club: B02 floor and stable table identities
    Manager->>Club: B03 prepare sessions, B04 configure tiers and offers
    Manager->>Club: B03 publish the configured night
    Club->>DB: Authorize venue, check versions, save stock and audit
    DB-->>Public: Committed venue change notification
    Public-->>App: VenueChanged
    App->>Public: Re-read A02/A04
    Public->>DB: Read current sellable inventory
    Desk->>Club: B05 Friday roster and B06 booking
    Desk->>Club: B07 arrival / entitlement scan
    Club->>DB: Validate venue, use window and unused entitlement; commit
    Club-->>Desk: Recorded or already used with original timestamp
```

Date generation is retryable. A closure entered after confirmation stops new sales and surfaces affected guests for follow-up; recorded payments and existing passes require an explicit disposition. A cancelled performance uses the existing cancellation/follow-up process and prevents new holds on affected stock.

## Reservation lifecycle

```mermaid
stateDiagram-v2
    [*] --> Held: A05 commits allocation
    Held --> Held: checkout attempt pending or same-key replay
    Held --> Confirmed: verified timely payment or zero-pay settlement
    Held --> Expired: deadline or closed booking window
    Held --> Failed: verified payment failure
    Held --> Released: explicit release before checkout starts
    Released --> Reconciliation: unexpected successful capture
    Expired --> Reconciliation: late successful capture
    Failed --> Reconciliation: subsequent successful capture
    Confirmed --> Confirmed: duplicate valid receipt or arrival
    Reconciliation --> Reconciliation: record investigation and resolution
```

Reservation, payment attempt, allocation, arrival and reconciliation case are separate records. Pending payment is displayed from a Held booking with an open attempt. An explicit pre-checkout release has its own Released state. Mismatched amount, currency, recipient or reused transaction creates an exception case without granting rights; a confirmed booking retains its original valid pass. A financial resolution closes the case with evidence; it never takes a reallocated table. Recorded arrival does not alter paid status.

## PromptPay, hosted-session recovery and front-desk handoff

For new holds Android submits the guest name, accepted policy, payment email and PromptPay method, then presents the returned QR in-app. Existing hosted sessions can still open their HTTPS URL in the external browser. Their return link opens the owned booking and reads A08. Only A07 can acknowledge a paid Stripe session and issue admission. Pending or delayed outcomes remain visible in My Bookings. A late capture cannot displace a second guest. Staff can find the confirmed reference in the same service night's roster, see the remaining amount and record arrival.

## Alternative and failure paths

| Trigger | Observable response and recovery |
|---|---|
| A05 conflict, including another guest winning T01 | Return conflict reason. Preserve night and party; update inventory and ask for another table. A changed price/terms requires explicit review. |
| Connection lost after hold commit | Restore per-user pending payload and original key; exact replay returns the same booking. Never submit a different selection until the uncertain attempt is recovered. |
| App closed while paying / redirect arrives before webhook | Resume through A08. Poll with backoff only while visible, refresh on resume; show My Bookings and support reference. |
| Callback before checkout URL was stored, duplicate/out of order, late payment | Atomic settlement/replay or reconciliation in DATA-MODEL. No second charge, pass, or reservation. |
| Identity changes mid-flow | Keep public venue/date only. Clear private state and requests from view. Recover owned holds only after the original account signs back in. |
| SignalR disconnect or many changes during selection | Maintain scroll, day and valid input. Coalesce invalidations; on reconnect or resume refresh snapshots. Last confirmed server response decides any write. |
| Membership removed, stale Studio form or generator conflict | Reject on server, preserve editable fields, reload the latest version. Show which dates were created/skipped; no silent overwrite. |
| Provider outage during live rollout | Allow calendar browsing. Disable payment when known unavailable, show expiry, recover uncertain provider sessions by reference. Staff see exceptions via B08. |
