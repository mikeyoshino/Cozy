# Native booking implementation

The customer app now opens native MAUI views for venue nights, selection, checkout, passes and booking history. NightDocument has been removed. The original booking web assets were archived under legacy-ui-reference/booking for comparison.

## Venue and reservations

VenueNightPage uses the existing venue profile, schedule, calendar, booking options, NightSelection and realtime subscriptions. It displays performer-specific photos and cross-midnight times, selectable dates, venue bookmarking, legacy offers, ticket tiers, deals, table selection and arrival choices. Review still obtains a server hold with the durable PendingHoldStore request key before navigating.

The shared NightSurface XAML lays out the scroll area, header, primary action and overlay. Rows are retained by identity and presentation state. Changing party size updates the existing counter, price, eligibility and floor buttons in place. The native floor scales all table and furniture coordinates from the 900 × 610 Studio design to the available width. The table list exposes the same eligibility and selected state.

## Checkout and passes

BookingCheckoutModel validates the booking name, email and consent. New dated and legacy holds submit PromptPay with the accepted policy version. Null-kind legacy holds use policy version zero when the server omits it. Existing hosted payment sessions open the external browser through an explicit hosted action or a retry of the existing session. New PromptPay checkout stays in the app.

A verified, processing, unexpired PromptPay hold displays the server payload as a native QRCoder image. The expiry timer uses the server clock anchor. On Android 10 and later the save action writes a PNG to Pictures/Cozy through MediaStore. Other targets use the system share/export sheet. The page hides booking details when suspended and verifies the account and server snapshot on resume. It also checks account identity around checkout calls and before exporting payment codes. It refreshes booking state after payment and through venue updates. Only the server can confirm a booking. The pass view displays available admission/group codes with existing redemption and expiry checks.

Booking history uses native sheets and retains account-scoped cached rows, offline fallback, sign-in, unread notices and mark-read, history drill-down and legacy confirmed detail cards. A newly held legacy booking opens native review directly.

## Verification

The mobile test project built with zero warnings and errors. With the local fixture API enabled, its executable reported 60 passing tests with no skips. The checkout model cases cover invalid contact data and consent, retained policy version and trimmed PromptPay data, and suppression of expired, unverified, hosted and confirmed payment QR codes. Existing NightSelection tests continue exercising table/deal/ticket selection. A source scan found no WebView, embedded checkout browser, JavaScript evaluation or booking.invalid bridge in the booking feature.

The Android emulator exercised the MOON date/table/review flow, development payment confirmation and history. See the [device verification record](DEVICE-VERIFICATION.md). Native layout parity, device QR export, reconnection during a real payment and iOS execution require device checks. Provider settlement requires a working provider and its authenticated callback. UI test results alone do not establish settlement.
