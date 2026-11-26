# Native Feed implementation

The Feed tab now opens a native MAUI page. FeedDocument and its JavaScript bridge were removed. The historical feed assets are archived under legacy-ui-reference/feed.

## Implemented

- A virtualized CollectionView renders cursor pages, deduplicates post IDs, and discards superseded searches. All, Following and Nearby filters apply to both regular and saved feeds. Post cards include photos, gallery, counts, mention links, venues and comment previews.
- Native sheets cover compose, comments/replies, likes, profiles/follows, saved posts, hide/mute, reports, own-post deletion, notifications and read-all. Like/save update the existing row optimistically and reconcile with the server. Native navigation links to booking history, radar, account and venues.
- The existing CozyApi and authentication handler serve the typed v2 feed/media routes. Stable idempotency keys accompany posts, uploads, comments and reports. Feed variants use cancellable streams from the shared client, bypassing the reusable URL image cache. Existing server headers are unchanged.
- The picker accepts up to four images, bounds the source size, downsamples JPEGs, and handles Android EXIF rotation/reflection. Upload attempts reopen the file and send StreamContent. Transient requests have bounded exponential retry. Account-scoped draft, photo and pending JSON files retain their legacy paths and keys. Writes use same-directory atomic replacement with a backup. Visible-page polling reconciles publication/media states.

## Evidence

On Windows with the local fixture API at port 5186, the mobile test project built without warnings or errors. The xUnit executable ran 72 tests with 72 passes, including live API checks. NativeFeedTests covers restoration of legacy JSON and account isolation, backup recovery, cursor races and deduplication, publication idempotency, streaming upload bytes and HTTP 204 responses.

## Verification still required

Android emulator evidence now covers feed likes/saves/comments/composer/notifications, native image selection through publication, and restored draft/attachment after force-stop. See the [device verification record](DEVICE-VERIFICATION.md). Native screenshot parity, physical-device picker behavior, the 1,000-post memory run, process death during a real upload, and iOS EXIF/orientation remain unverified. Native search selection and social sheets need interaction checks against the old UI. Ancillary result lists inside social sheets currently append rows into a ScrollView. Private feed media has no persistent cache or prefetch. Explicitly public artist images use a bounded, header-aware memory cache and a two-post lookahead. FeedImagePolicyTests covers private/external exclusions, response policy changes, cancellation, cache reuse and synchronous account reset. Original JPEG bytes are bounded in memory during compression; upload uses a file stream.
