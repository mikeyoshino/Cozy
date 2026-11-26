# Feature map

> ทุก layer ใช้พาธเดียวกัน: `Features/<Slice>/...` — เปิดโฟลเดอร์ slice ไหนก็เจอของทุกชั้นของ slice นั้น
> โครงสร้างนี้ถูกบังคับด้วย `tests/Cozy.Architecture.Tests/StructureTests.cs`

| Slice | Contracts (request/response/validator/error code) | Handler | Controller | Entity | EF configuration |
|---|---|---|---|---|---|
| Identity | `Cozy.Contracts/Features/Identity/` | `Cozy.Application/Features/Identity/` | `Cozy.Api/Features/Identity/` | `Cozy.Domain/Features/Identity/User.cs` | `Cozy.Infrastructure/Features/Identity/UserConfiguration.cs` |
| Venues | `.../Features/Venues/` | `.../Features/Venues/` | `.../Features/Venues/` | `.../Features/Venues/Venue.cs` | `.../Features/Venues/VenueConfiguration.cs` |
| Genres | `.../Features/Genres/` | `.../Features/Genres/` | `.../Features/Genres/` | `.../Features/Genres/Genre.cs` | `.../Features/Genres/GenreConfiguration.cs` |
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
| Gigs | `CreateGig`, `GetVenueSchedule` |
| Radar | `SearchRadar` (คืน artist events จาก Gig + Artist + Venue + TicketType) |
| Feed | `CreatePost`, `GetFeed` |
| Ticketing | `PurchaseTicket`, `CheckInTicket` |
| Marketplace | `CreateListing`, `BuyListing` |

## ของที่ใช้ร่วมทุก feature (ไม่อยู่ใน `Features/`)

| project | path | มีอะไร |
|---|---|---|
| Cozy.Contracts | `Common/` | `BaseResponse`, `ApiResponse<T>`, `Result<T>`, `ApiError`, `CommonErrorCode` |
| Cozy.Application | `Abstractions/` | `IRepository<T>`, `IUnitOfWork`, `ICurrentUser`, `ITokenService` |
| Cozy.Application | `Common/Behaviors/` | `ValidationBehavior`, `LoggingBehavior`, `CozyValidationException` |
| Cozy.Api.Shared | `Controllers/` | `ApiControllerBase` (แปลง `Result<T>` → envelope) |
| Cozy.Api.Shared | `Errors/` | `CozyExceptionHandler`, `DomainErrors` |
| Cozy.Infrastructure | `Persistence/` | `CozyDbContext`, `SnakeCaseConvention`, `Repositories/EfRepository<T>` |
