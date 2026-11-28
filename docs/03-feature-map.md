# Feature map

> ทุก layer ใช้พาธเดียวกัน: `Features/<Slice>/...` — เปิดโฟลเดอร์ slice ไหนก็เจอของทุกชั้นของ slice นั้น
> โครงสร้างนี้ถูกบังคับด้วย `tests/Cozy.Architecture.Tests/StructureTests.cs`

| Slice | Contracts (request/response/validator/error code) | Handler | Controller | Entity | EF configuration |
|---|---|---|---|---|---|
| Identity | `Cozy.Contracts/Features/Identity/` | `Cozy.Application/Features/Identity/` | `Cozy.Api/Features/Identity/` | `Cozy.Domain/Features/Identity/User.cs` | `Cozy.Infrastructure/Features/Identity/UserConfiguration.cs` |
| Venues | `.../Features/Venues/` | `.../Features/Venues/` | `.../Features/Venues/` | `.../Features/Venues/Venue.cs` | `.../Features/Venues/VenueConfiguration.cs` |
| Genres | `.../Features/Genres/` | `.../Features/Genres/` | `.../Features/Genres/` | `.../Features/Genres/Genre.cs` | `.../Features/Genres/GenreConfiguration.cs` |
| Profiles | `.../Features/Profiles/` | `.../Features/Profiles/` | `.../Features/Profiles/` | `.../Features/Profiles/UserProfile.cs`, `UserGenre.cs`, `PublicProfilePhoto.cs` | `.../Features/Profiles/` |
| Chat | `.../Features/Chat/` | `.../Features/Chat/` | `.../Features/Chat/` | `Conversation.cs`, `ConversationMember.cs`, `ChatMessage.cs`, `ChatAttachment.cs`, `ChatOutbox.cs` | `.../Features/Chat/` |
| Artists | `.../Features/Artists/` | — | — | `.../Features/Artists/Artist.cs` | `.../Features/Artists/ArtistConfiguration.cs` |
| Gigs | `.../Features/Gigs/` | `.../Features/Gigs/` | `.../Features/Gigs/` | `.../Features/Gigs/Gig.cs` | `.../Features/Gigs/GigConfiguration.cs` |
| Radar | `.../Features/Radar/` | `.../Features/Radar/` | `.../Features/Radar/` | (ใช้ Venue, Artist, Gig, TicketType) | (ใช้ของเดิม ไม่มี entity ของตัวเอง) |
| Feed | `.../Features/Feed/` | `.../Features/Feed/` | `.../Features/Feed/` | `.../Features/Feed/Post.cs` | `.../Features/Feed/PostConfiguration.cs` |
| Ticketing | `.../Features/Ticketing/` | `.../Features/Ticketing/` | `.../Features/Ticketing/` | `.../Features/Ticketing/Ticket.cs` | `.../Features/Ticketing/TicketConfiguration.cs` |
| Marketplace | `.../Features/Marketplace/` | `.../Features/Marketplace/` | `.../Features/Marketplace/` | `.../Features/Marketplace/Listing.cs` | `.../Features/Marketplace/ListingConfiguration.cs` |

Customer HTTP controllers live in `Cozy.Api/Features`. Store HTTP controllers live in `Cozy.Club.Api/Features`. The Club host exposes `CreateVenue`, `CreateGig`, `CheckInTicket` and its signed-in account endpoint. Application handlers retain their feature paths across hosts.

## Use cases ต่อ slice

| Slice | Use cases |
|---|---|
| Identity | `VerifyOtp`, `GetMe` |
| Venues | `CreateVenue`, `GetVenue` |
| Genres | `GetGenres` |
| Profiles | `GetOwnProfile`, `UpdateOwnProfile`, `DiscoverProfiles`, `GetPublicProfile` |
| Chat | `StartDirect`, `SendMessage` |
| Parties | Create/list/detail, request/approve/reject/withdraw/leave/end/cancel, bounded member pages |
| Social push | Revisioned device registration/removal, generic coalesced provider notifications |
| Gigs | `CreateGig`, `GetVenueSchedule` |
| Radar | `SearchRadar` (คืน artist events จาก Gig + Artist + Venue + TicketType) |
| Feed | `CreatePost`, `GetFeed` |
| Ticketing | `PurchaseTicket`, `CheckInTicket` |
| Marketplace | `CreateListing`, `BuyListing` |

## Profile and discovery boundaries

`GET`/`PUT /api/v1/me/profile` derive the owner from authentication. The private
profile contains a date-only birth date and saved genre IDs. Updates require the
loaded profile version; a stale edit returns a conflict without changing the
name, bio or preferences.

`GET /api/v1/profiles/discover` ranks shared genres and excludes the caller and
both directions of a block. Its protected cursor belongs to the caller and
preference version. Concurrently filtered pages can be empty while still
returning a continuation cursor.

`GET /api/v1/profiles/{userId}` returns public fields and self-declared age, never
the full birth date or identity credentials. Public photo bindings are separate
from private uploads; photo publication and the complete Chat/Party surfaces are
not established by the profile/discovery milestone alone.

## Durable direct-message boundary

`POST /api/v1/chat/direct` returns one canonical room for two distinct users.
Opening an empty room does not reserve the introduction: its first committed
text sender becomes the initiator. That account can send one text introduction
until the other participant replies. The accepting reply is text-only.

`POST /api/v1/chat/conversations/{conversationId}/messages` uses an authenticated
sender and a stable client message ID. A conflicting nonempty body room ID is
rejected; retries of the same room/payload return the same saved message.
PostgreSQL commits the message, sequence, consent, quota and outbox together.
Saved timestamps use UTC microsecond precision so the first response and replay
match exactly.

History and list endpoints use active grants and membership boundaries. Read POSTs
advance only the caller's persisted visible cursor; history/list/reconnect alone
never prove read. Eligible reader pages exclude the sender and pre-join baselines.
`/hubs/social` is authenticated and emits private `SocialChanged` invalidations.
Claimed PostgreSQL outbox work is at-least-once; clients catch up by HTTP. A separate
persisted room lease coalesces receipt fanout across replicas.

Party hosts count toward capacity, with no product capacity maximum. Age policy
uses private self-declared DOB on the venue-local event day; approval revalidates
both users under shared profile/party locks. Pending requests do not unlock chat.
Ending/cancelling closes admission without deleting approved members' history.

Private chat images use opaque IDs and current authorized no-store downloads.
The existing image worker validates/normalizes JPEG, PNG and WebP; private uploads
allow 10 MiB while Feed remains 6 MiB. Explicit public photo bindings are separate.
Block/report and privileged claim/resolve/restrict/tombstone paths are real.
FCM HTTP v1 and APNs HTTP/2 adapters require external credentials: provider
acceptance is not delivery/read, and missing configuration is not success.
Production capacity, iOS and live-provider delivery require their own qualification.

## ของที่ใช้ร่วมทุก feature (ไม่อยู่ใน `Features/`)

| project | path | มีอะไร |
|---|---|---|
| Cozy.Contracts | `Common/` | `BaseResponse`, `ApiResponse<T>`, `Result<T>`, `ApiError`, `CommonErrorCode` |
| Cozy.Application | `Abstractions/` | `IRepository<T>`, `IUnitOfWork`, `ICurrentUser`, `ITokenService` |
| Cozy.Application | `Common/Behaviors/` | `ValidationBehavior`, `LoggingBehavior`, `CozyValidationException` |
| Cozy.Api.Shared | `Controllers/` | `ApiControllerBase` (แปลง `Result<T>` → envelope) |
| Cozy.Api.Shared | `Errors/` | `CozyExceptionHandler`, `DomainErrors` |
| Cozy.Infrastructure | `Persistence/` | `CozyDbContext`, `SnakeCaseConvention`, `Repositories/EfRepository<T>` |
