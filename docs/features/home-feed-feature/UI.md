> The customer Feed, Radar, booking screens and startup animation now use native MAUI. The Android emulator run covers the flows listed in the [device verification record](../mobile-native-migration/DEVICE-VERIFICATION.md). iOS and real Stripe settlement still require verification. See the [native architecture](../mobile-native-migration/ARCHITECTURE.md).


# Home feed UI

Reference — [supplied interactive mock](<C:/Users/Admin/Downloads/cozy-home-feed(2).html>). Feature IDs are defined in [SPEC](SPEC.md).

| ID | Reference functions | Screen and behavior | Loading, empty and error |
|---|---|---|---|
| F01 | home, postCard, socialNav | Compact header, cards, author/check-in, images, actions, timestamps and navigation | Skeleton on first load, retain items during pagination, inline retry, genuine end-of-feed |
| F02 | showComposer, composeReady, h-publish | Text/counter, photos/remove, check-in, emoji, mentions, publish | Per-image upload/processing/retry; preserve draft; disable empty/invalid publish |
| F03 | showCheckin, locationRows, h-venue-radar | Search and suggested venue, choose/change/remove; real venue route | Debounced search; no match; permission denied still permits search |
| F04 | updateMentions, insertInto, emojiMarkup | Suggestions at caret, keyboard selection, profile links | Cancel stale search; safe escaped text; no results |
| F05 | h-heart, showLikers, h-comment-heart | Optimistic heart, authoritative count and likers sheet | Roll back failed action version only; paginated empty likers |
| F06 | showComments, h-reply-to, h-send-reply | Root/reply thread, reply context, quick emoji and mentions | Retain scroll/draft, failed reply retry, deleted target state |
| F07 | showPostMenu, h-delete-confirm | Saved, hide, mute, own delete confirmation | Persistent preference, empty saved collection, retry and undo where approved |
| F08 | showPerson, h-my-posts, h-follow | Profile, own posts, follow desired state | Loading, missing profile, empty posts, rollback |
| F09 | showNotifications, h-notification | Unread dot/list, read-all, target navigation | Empty list; deleted/hidden target message; retry |
| F10 | showReport, hReportForm | Five reasons, submit and personal hide | Reason required, duplicate report returns existing submission, failed send retains reason |
| F11 | searchPosts, visiblePosts | Search results and all/following/nearby | Wordmark opens search and modes; location-denied fallback; stale search cancellation |
| F12 | postCard, showPhoto | Inline swipe carousel and dots; full-screen viewer deliberately omitted, matching the final mock | Aspect-ratio placeholder, failed image retry, accessible alt text |

Composer accepts text OR image OR check-in. Returning from venue selection or emoji preserves text and selection. Closing/reopening restores local draft. Posting while processing creates an owner-only pending card; retryable failure offers retry; permanent failure offers confirmed removal. A venue tag opens actual venue context and existing booking flow, rather than hardcoded MOON data.

All text is localized. Provide focus trapping/restoration, escape/back support, touch targets, screen-reader labels, reduced motion and contrast. Compare screenshots at identical viewport scales with mock typography, spacing, icon sizes, card width and sheet height. Demo disclaimers and sample identities are replaced with localized product states and real data.

## Native customer UI

FeedPage uses a virtualized CollectionView, native post cards and sheets for writing, replies, profiles and notifications. On Android the current device run exercised reactions, saving, comments, composing and notifications. The picker/upload path produced a published image after worker processing. An offline publication attempt followed by force-stop restored the draft and its attachment. See the [native device verification record](../mobile-native-migration/DEVICE-VERIFICATION.md).

## Historical browser presentation decisions (2026-11-25)

- `FeedPage` hosts packaged `Resources/Raw/feed/index.html`, CSS and readable JavaScript through `FeedDocument`. Styles derive from the supplied mock; production assets contain no sample people, posts, atlas imagery or demo-only state. Data comes from authenticated v2 endpoints.

- The compact header has create on the left, activity on the right, and an accessible search button on the Cozy wordmark. Search opens a sheet containing text and All/Following/Nearby modes. Denying location keeps the current mode and permits text/all-feed browsing.

- Home uses the mock navigation: Home, Radar, Saved, Bookings, You. Radar goes to the existing Radar tab; Bookings opens the existing history screen; You opens the public profile and its account link opens the existing account screen. Other app tabs remain accessible from their existing screens. This is a feed-local navigation replacement.

- A tagged venue opens the existing `VenueNightPage` with its real ID/name and a new navigation session. The same venue schedule/options/checkout flow is used from Radar. Returning retains the feed document and its anchor.

- Images remain inline, with a 4:5 placeholder, scroll snapping, active dots and load-failure retry. Gallery offsets survive reactions, pagination and polling. Medium rendition is preferred; the largest available rendition is the fallback.

- Thai labels are loaded from `FeedStrings.resx`; server text and handles are escaped. Mention suggestions show display names but insert stable public handles with UTF-16 spans. Native API credentials never enter the document.

- Sheets trap keyboard focus, restore the opener, support Escape/native Back, have accessible control names and reduced-motion styling. A recoverable upload or comment failure retains input and its idempotency key.

## Historical WebView and browser validation

`tests/visual/home_feed_mobile.py --mock <supplied HTML> --out <directory>` exercises 32 flow groups using a test-only native transport adapter. It captures reference/feed/composer/comments/notifications images. At 390 x 844 the reference and implemented first media rectangle both measure x=0, y=130, width=390, height=487.5; this is a geometry check, not a claim of identical data or a full-image pixel match. The source mock images are used only by this test runner.

On Pixel 7 emulator-5554, the installed Android APK was tested against the live API at port 5186 and RabbitMQ/media worker: actual account sign-in, feed load, Android file selection, JPEG conversion/upload, Ready status, published image delivery, post like/save, comment creation, offline failed publish, process restart and restored draft. Screenshots are collected in `.temp/home-feed-mobile/` for review. iOS/macOS codec fallback is implemented but was not device-tested in this Windows environment.

## Implemented back office

These screens reuse Cozy management components; no separate management mock was supplied. The implemented routes are /admin/login and /admin/feed.

- Post list/detail with author, venue, date, publication status and report filters. Preview attachments/comments. Remove/restore requires permission, reason and expected version.

- Report queue/detail with reason, status, reviewer assignment, content evidence and resolution audit.

- Media jobs with state, age, attempts, sanitized errors and permitted transient retry.

Use existing Cozy table, pagination, modal and validated input components where compatible. New shared components use Cozy prefix. Blazor screens use `.razor` plus `.razor.cs`. Every management screen needs loading, empty, forbidden, retry and stale-version conflict states. Platform-wide moderation must not inherit ordinary venue permissions.


Historical WebView artifact set: `.temp/home-feed-mobile/build.log` (Android x64 embedded APK, zero warnings/errors), `results.json` (32 browser flow groups), `geometry.json` (reference media rectangle), `native-results.json` (checked-in `tests/visual/home_feed_device.py` live/offline/restart runner), and `native-final-results.json` (native unchanged-image-node and zero-pending-card checks). `native-final-clean-feed.png` shows the live processed medium image; `native-recovered-draft.png`, `native-venue-navigation.png`, `native-bookings-navigation.png` and `native-radar-navigation.png` cover recovery and existing destinations. Unchanged image DOM nodes are transplanted during feed updates to prevent no-store image re-fetch/flicker.
