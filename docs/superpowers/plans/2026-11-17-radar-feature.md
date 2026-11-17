# Radar Feature Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpower-subagent-driven-development (recommended) or superpower-executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** ให้แท็บเรดาร์แสดงศิลปินที่เล่นคืนนี้ในรัศมีที่เลือก บนแผนที่ Google พร้อมกรองแนวเพลงและดูรายละเอียด/ตารางร้านได้ในหน้าเดียว

**Architecture:** Backend เพิ่ม `Genre` + field `Artist.ImageUrl`/`Venue.Area` แล้วเปลี่ยน `SearchRadar` ให้คืน `RadarEvent` (ศิลปิน+ร้าน+เวลา+ราคา+ระยะ) โดยแยกตรรกะกรองเป็น pure `RadarEventFactory` ที่ unit-test ได้โดยไม่ต้องมี DB ฝั่ง mobile เพิ่ม `ILocationProvider` (GPS + fallback ทองหล่อ), `IMapSurface` (ครอบ MPowerKit.GoogleMaps) และ `RadarViewModel` ที่อยู่ใน `Cozy.Mobile.Core` เพื่อให้เทสต์ได้โดยไม่ต้องมี emulator

**Tech Stack:** .NET 10 · ASP.NET Core controllers · MediatR · EF Core 10/PostgreSQL · xUnit v3 · .NET MAUI 10 · MPowerKit.GoogleMaps 4.0.0 · Google Maps SDK

**Spec:** `docs/superpowers/specs/2026-11-17-radar-feature-design.md`

## Global Constraints

- ทุก project build ด้วย `TreatWarningsAsErrors=true` — 0 warning คือเกณฑ์ผ่าน
- Namespace ตรงกับโฟลเดอร์ และทุก slice อยู่ใต้ `Features/<Slice>/` ของทุก project
- Contract อยู่ `Cozy.Contracts` และห้ามอ้าง EF/ASP.NET
- Handler ใช้ `IRepository<T>` + `IUnitOfWork` เท่านั้น ห้ามใช้ `DbContext` ตรง ๆ
- ทุก endpoint ต้องมี `[EndpointName(<RouteName>)]` และ `RouteName` เป็น kebab-case
- Response envelope `{ success, code?, message?, data }` — สำเร็จไม่มี `code`
- เวลาท้องถิ่น `Asia/Bangkok`; `Gig` เก็บ `DateOnly Date` + `TimeOnly StartsAt/EndsAt`
- Mobile: `net10.0-android` (iOS/Mac เฉพาะ macOS), ปิด Central Package Management
- รัศมี 0.5–50 กม., ค่าเริ่มต้น 5 กม.; fallback center = ทองหล่อ (13.7400, 100.5820)
- ห้าม hardcode Google Maps key ใน source — อ่านจาก `AndroidManifest` placeholder เท่านั้น

## Review Focus

- **start time คร่อมเที่ยงคืน** — gig ที่เริ่ม 23:30 หรือ 03:30 ของวันถัดไปต้องอยู่ใน "คืนนี้"; 17:59 และ 04:00 ต้องไม่อยู่
- **ตำแหน่งถูกปฏิเสธ** — ต้องยังเห็นรายการ+แผนที่ที่ทองหล่อ พร้อมป้าย "ตำแหน่งตัวอย่าง" ไม่ใช่จอว่าง
- **ไม่มีอีเวนต์ในรัศมี** — ต้องเห็นข้อความชวนขยายรัศมี ไม่ใช่แผนที่เปล่าเงียบ ๆ
- **ลากสไลเดอร์รัศมีรัว ๆ** — ต้องยิง API ครั้งเดียวด้วยค่าสุดท้าย (debounce 400ms + ยกเลิก request เก่า)
- **รูปศิลปินโหลดไม่ได้ / ไม่มีรูป** — ต้องแสดง placeholder ไม่ใช่ pin ว่างหรือ crash

---

### Task 1: Domain — Genre + Artist.ImageUrl + Venue.Area

**Files:**
- Create: `src/server/Cozy.Domain/Features/Genres/Genre.cs`
- Modify: `src/server/Cozy.Domain/Features/Artists/Artist.cs`
- Modify: `src/server/Cozy.Domain/Features/Venues/Venue.cs`
- Test: `tests/Cozy.Api.UnitTests/Features/Genres/GenreTests.cs`

**Interfaces:**
- Produces: `Genre.Create(string slug, string name, int sortOrder) -> Genre`; `Genre.Slug/Name/SortOrder`; `Artist.Create(..., string? imageUrl = null)`; `Artist.ImageUrl`; `Venue.Create(..., string? area = null)`; `Venue.Area`

- [ ] **Step 1: เขียนเทสต์ที่ยังไม่ผ่าน**

```csharp
public sealed class GenreTests
{
  [Fact] public void Slug_is_required_and_normalised_to_lowercase()
  {
    var genre = Genre.Create("Indie", "Indie", 1);
    Assert.Equal("indie", genre.Slug);
  }

  [Theory][InlineData("")][InlineData("has space")][InlineData("UPPER!")]
  public void Invalid_slug_is_rejected(string slug) =>
    Assert.Throws<DomainException>(() => Genre.Create(slug, "Indie", 1));

  [Fact] public void Sort_order_cannot_be_negative() =>
    Assert.Throws<DomainException>(() => Genre.Create("indie", "Indie", -1));
}
```

- [ ] **Step 2: รันให้เห็นว่า fail**

Run: `dotnet test tests/Cozy.Api.UnitTests/Cozy.Api.UnitTests.csproj --filter GenreTests`
Expected: FAIL — `Genre` ไม่มี

- [ ] **Step 3: เขียน `Genre`, เพิ่ม field**

`Genre : AggregateRoot<GenreId>` มี `Slug` (trim + lowercase), `Name`, `SortOrder`; validate ด้วย `Guard` + `DomainException("genre_slug_invalid", ...)`.
`Artist`: เพิ่ม `public string? ImageUrl { get; private set; }` และ parameter `string? imageUrl = null` ท้าย `Create` (trim, null ถ้าว่าง)
`Venue`: เพิ่ม `public string? Area { get; private set; }` และ parameter `string? area = null` ท้าย `Create`

- [ ] **Step 4: รันเทสต์ให้ผ่าน**

Run: `dotnet test tests/Cozy.Api.UnitTests/Cozy.Api.UnitTests.csproj --filter GenreTests`
Expected: PASS 4 tests

- [ ] **Step 5: Commit**

```bash
git add src/server/Cozy.Domain tests/Cozy.Api.UnitTests
git commit -m "feat(domain): genre aggregate, artist image, venue area"
```

---

### Task 2: Infrastructure — mapping, migration, seed

**Files:**
- Create: `src/server/Cozy.Infrastructure/Features/Genres/GenreConfiguration.cs`
- Create: `src/server/Cozy.Infrastructure/Persistence/Migrations/*` (generated)
- Modify: `src/server/Cozy.Infrastructure/Persistence/CozyDbContext.cs`
- Modify: `src/server/Cozy.Infrastructure/Persistence/DatabaseBootstrap.cs`
- Test: `tests/Cozy.Architecture.Tests/PersistenceModelTests.cs`

**Interfaces:**
- Consumes: `Genre.Create(...)`, `Artist.Create(..., imageUrl)`, `Venue.Create(..., area)`
- Produces: ตาราง `genres`; `DatabaseBootstrap` seed 6 genres + 5 venues + 6 artists + 6 gigs คืนนี้ + ticket types

- [ ] **Step 1: เพิ่มเทสต์ model**

```csharp
[Fact]
public void Genres_table_uses_snake_case()
{
  var genre = dbContext.Model.GetEntityTypes().Single(e => e.ClrType.Name == "Genre");
  Assert.Equal("genres", genre.GetTableName());
}
```

- [ ] **Step 2: รันให้ fail**

Run: `dotnet test tests/Cozy.Architecture.Tests/Cozy.Architecture.Tests.csproj --filter PersistenceModelTests`
Expected: FAIL — `Genre` ไม่ถูก map

- [ ] **Step 3: เพิ่ม mapping + DbSet + seed + migration**

`GenreConfiguration`: key/`HasConversion`/`Slug` unique index/`SortOrder`.
`CozyDbContext`: `public DbSet<Genre> Genres => Set<Genre>();`
`DatabaseBootstrap`: เปลี่ยน `EnsureCreatedAsync()` → `MigrateAsync()`; seed genres (indie/jazz/electronic/hiphop/rock/acoustic พร้อม `SortOrder` 1..6), ร้าน 5 แห่งในทองหล่อ–เอกมัย (ตั้ง `Area`), ศิลปิน 6 คน (`ImageUrl` จาก `https://picsum.photos/seed/<slug>/200`), gig คืนนี้ 6 รายการ (บางรายการข้ามเที่ยงคืน) + ticket types (หนึ่ง gig ไม่มีตั๋ว)
สร้าง migration: `dotnet ef migrations add AddGenresAndRadarFields -p src/server/Cozy.Infrastructure -s src/server/Cozy.Api`

- [ ] **Step 4: รันเทสต์ + build**

Run: `dotnet build Cozy.sln && dotnet test tests/Cozy.Architecture.Tests/Cozy.Architecture.Tests.csproj`
Expected: PASS ทุกตัว

- [ ] **Step 5: Commit**

```bash
git add src/server/Cozy.Infrastructure tests/Cozy.Architecture.Tests
git commit -m "feat(infra): genres table, radar fields, seed and migration"
```

---

### Task 3: Contracts — radar response + genres query

**Files:**
- Modify: `src/server/Cozy.Contracts/Features/Radar/SearchRadar/SearchRadarQuery.cs`
- Create: `src/server/Cozy.Contracts/Features/Genres/GenresErrorCode.cs`
- Create: `src/server/Cozy.Contracts/Features/Genres/GetGenres/GetGenresQuery.cs`
- Test: `tests/Cozy.Mobile.Tests/CozyApiTests.cs` (เพิ่มภายหลังใน Task 7 — task นี้ตรวจด้วย build)

**Interfaces:**
- Produces: `RadarEvent(Guid Id, Guid ArtistId, string ArtistName, string? ArtistImageUrl, Guid VenueId, string VenueName, string? VenueArea, DateTime StartsAt, decimal? PriceFrom, string Currency, double DistanceKm, IReadOnlyList<Guid> GenreIds)`; `SearchRadarResponse(IReadOnlyList<RadarEvent> Events)`; `GetGenresQuery : IRequest<Result<GetGenresResponse>>` (`RouteTemplate = "api/v1/genres"`, `RouteName = "genres-get"`); `GetGenresResponse(IReadOnlyList<GenreDto> Genres)`; `GenreDto(Guid Id, string Slug, string Name)`

- [ ] **Step 1: แก้ `SearchRadarQuery.cs`**

แทน `RadarVenue`/`SearchRadarResponse(IReadOnlyList<RadarVenue>)` ด้วย record ตาม Interfaces ด้านบน (validator เดิมคงอยู่)

- [ ] **Step 2: เพิ่ม `GetGenresQuery.cs` + `GenresErrorCode.cs`**

enum มีสมาชิก `GenreNotFound = 1700` พร้อม `[ApiError(404, "ไม่พบแนวเพลงนี้")]`

- [ ] **Step 3: ตรวจว่า compile ผ่าน**

Run: `dotnet build src/server/Cozy.Contracts/Cozy.Contracts.csproj`
Expected: BUILD SUCCEEDED (handler/controller จะพังชั่วคราว — task ถัดไปแก้)

- [ ] **Step 4: Commit**

```bash
git add src/server/Cozy.Contracts
git commit -m "feat(contracts): radar event response and genres query"
```

---

### Task 4: Application — pure `RadarEventFactory`

**Files:**
- Create: `src/server/Cozy.Application/Features/Radar/SearchRadar/RadarEventFactory.cs`
- Test: `tests/Cozy.Api.UnitTests/Features/Radar/RadarEventFactoryTests.cs`

**Interfaces:**
- Produces: `RadarEventFactory.Build(IReadOnlyCollection<Venue> venues, IReadOnlyCollection<Gig> gigs, IReadOnlyCollection<Artist> artists, IReadOnlyCollection<TicketType> ticketTypes, double latitude, double longitude, double radiusKm, IReadOnlyCollection<Guid>? genreIds, DateTime windowStart, DateTime windowEnd, int take) -> IReadOnlyList<RadarEvent>`

- [ ] **Step 1: เขียนเทสต์ 5 ตัว (ยังไม่ผ่าน)**

```csharp
// 1) ระยะ: ร้านที่ 0.1 กม. อยู่ในผล, ร้านที่ 30 กม. ไม่อยู่
// 2) เวลา: gig 23:30 (วันนี้) และ 03:30 (พรุ่งนี้) อยู่; 17:59 และ 04:00 ไม่อยู่
//    window = today 18:00 .. tomorrow 04:00
// 3) genre: ส่ง genreIds ของศิลปิน → เจอ; genre อื่น → ไม่เจอ
// 4) priceFrom: gig มี ticket 450/350 → 350; ไม่มี ticket → null
// 5) ordering: ผลลัพธ์เรียงตาม DistanceKm น้อย→มาก และตัดตาม take
```

- [ ] **Step 2: รันให้ fail**

Run: `dotnet test tests/Cozy.Api.UnitTests/Cozy.Api.UnitTests.csproj --filter RadarEventFactoryTests`
Expected: FAIL — type ไม่มี

- [ ] **Step 3: เขียน factory**

โหลด venue ตาม `VenueId`, join gigs/artists/ticketTypes ในหน่วยความจำ; คำนวณ `startsAt = gig.Date.ToDateTime(gig.StartsAt)`; กรอง `[windowStart, windowEnd)`; คำนวณ Haversine (สูตรเดียวกับ seed/radar เดิม) ปัด 1 ตำแหน่ง; `priceFrom = ticketTypes.Where(t => t.GigId == gig.Id.Value).Min(price)` หรือ null; `genreIds` = union ของศิลปินใน lineup; กรอง genre ถ้าส่งมา; เรียงระยะแล้ว `Take(take)`

- [ ] **Step 4: รันให้ผ่าน**

Run: `dotnet test tests/Cozy.Api.UnitTests/Cozy.Api.UnitTests.csproj --filter RadarEventFactoryTests`
Expected: PASS 5 tests

- [ ] **Step 5: Commit**

```bash
git add src/server/Cozy.Application tests/Cozy.Api.UnitTests
git commit -m "feat(application): pure radar event factory"
```

---

### Task 5: Application — handlers (radar + genres)

**Files:**
- Modify: `src/server/Cozy.Application/Features/Radar/SearchRadar/SearchRadarHandler.cs`
- Create: `src/server/Cozy.Application/Features/Genres/GetGenres/GetGenresHandler.cs`

**Interfaces:**
- Consumes: `RadarEventFactory.Build(...)`, `IRepository<Venue>`, `IRepository<Gig>`, `IRepository<Artist>`, `IRepository<TicketType>`, `IRepository<Genre>`
- Produces: `SearchRadarHandler : IRequestHandler<SearchRadarQuery, Result<SearchRadarResponse>>`; `GetGenresHandler : IRequestHandler<GetGenresQuery, Result<GetGenresResponse>>`

- [ ] **Step 1: เขียน handler Radar**

โหลด venues (active + bounding box), gigs (`Date` อยู่ใน [today, tomorrow], `!IsCancelled`), artists ตาม lineup, ticketTypes ตาม gigIds แล้วเรียก factory ด้วย window `DateTime.Today.AddHours(18)` ถึง `DateTime.Today.AddDays(1).AddHours(4)`

- [ ] **Step 2: เขียน handler Genres**

`genres.Query().OrderBy(g => g.SortOrder).ToListAsync(ct)` แล้ว map เป็น `GenreDto`

- [ ] **Step 3: build + รันเทสต์เดิม**

Run: `dotnet build Cozy.sln && dotnet test tests/Cozy.Api.UnitTests/Cozy.Api.UnitTests.csproj`
Expected: BUILD OK, PASS ทุกตัว

- [ ] **Step 4: Commit**

```bash
git add src/server/Cozy.Application
git commit -m "feat(application): radar and genres handlers"
```

---

### Task 6: Api — genres controller

**Files:**
- Create: `src/server/Cozy.Api/Features/Genres/GenresController.cs`
- Modify: `src/server/Cozy.Api/GlobalUsings.cs` (ถ้าต้องใช้ namespace ใหม่)

**Interfaces:**
- Consumes: `GetGenresQuery`
- Produces: `GET /api/v1/genres` → `{ success, data: { genres: [...] } }`, `[EndpointName("genres-get")]`, `[AllowAnonymous]`

- [ ] **Step 1: เขียน controller**

```csharp
[ApiController]
public sealed class GenresController(ISender sender) : ApiControllerBase
{
  [HttpGet(GetGenresQuery.RouteTemplate)]
  [EndpointName(GetGenresQuery.RouteName)]
  [AllowAnonymous]
  public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
    ToActionResult(await sender.Send(new GetGenresQuery(), cancellationToken));
}
```

- [ ] **Step 2: build + architecture tests**

Run: `dotnet build Cozy.sln && dotnet test tests/Cozy.Architecture.Tests/Cozy.Architecture.Tests.csproj`
Expected: BUILD OK, PASS (structure tests บังคับ contract/endpoint pairing)

- [ ] **Step 3: Commit**

```bash
git add src/server/Cozy.Api
git commit -m "feat(api): genres endpoint"
```

---

### Task 7: Mobile Core — contracts, location, map abstractions, VM

**Files:**
- Modify: `src/mobile/Cozy.Mobile.Core/Api/ICozyApi.cs`
- Modify: `src/mobile/Cozy.Mobile.Core/Api/CozyApi.cs`
- Create: `src/mobile/Cozy.Mobile.Core/Location/ILocationProvider.cs`
- Create: `src/mobile/Cozy.Mobile.Core/Map/IMapSurface.cs`
- Modify: `src/mobile/Cozy.Mobile.Core/Radar/RadarViewModel.cs` (ย้ายมาจาก `Cozy.User.App/Features/Radar/RadarViewModel.cs`)
- Test: `tests/Cozy.Mobile.Tests/CozyApiTests.cs`, `tests/Cozy.Mobile.Tests/RadarViewModelTests.cs`

**Interfaces:**
- Produces: `ICozyApi.SearchRadarAsync(SearchRadarQuery, CancellationToken = default) -> Task<ApiResult<SearchRadarResponse>>`; `ICozyApi.GetGenresAsync(CancellationToken = default) -> Task<ApiResult<GetGenresResponse>>`; `GeoPoint(double Latitude, double Longitude)`; `LocationStatus { Granted, Denied, Unavailable }`; `LocationResult(LocationStatus Status, GeoPoint? Point)`; `ILocationProvider.GetCurrentAsync(CancellationToken = default) -> Task<LocationResult>`; `MapPin(Guid EventId, double Latitude, double Longitude, string? ImageUrl, string Title, string Subtitle)`; `IMapSurface { event EventHandler<Guid>? PinSelected; void SetCenter(double lat, double lng); void SetRadius(double radiusKm); void SetPins(IReadOnlyList<MapPin> pins); void SelectPin(Guid? eventId); }`; `RadarDefaults.Thonglor` + `RadarDefaults.DefaultRadiusKm`

- [ ] **Step 1: เขียนเทสต์ client (2 ตัว)**

```csharp
[Fact] public async Task Radar_events_are_deserialised()   // payload มี events + priceFrom null
[Fact] public async Task Genres_are_deserialised()          // payload มี genres 2 รายการ
```

- [ ] **Step 2: รันให้ fail** — `dotnet build tests/Cozy.Mobile.Tests` ; Expected: FAIL

- [ ] **Step 3: แก้ `ICozyApi`/`CozyApi` + เพิ่ม abstractions**

`SearchRadarAsync` ใช้ `query.Path` ผ่าน `GetAsync<SearchRadarResponse>`; `GetGenresAsync` ใช้ `new GetGenresQuery().Path`

- [ ] **Step 4: เขียนเทสต์ ViewModel 4 ตัว**

```csharp
// 1) location denied → Center == Thonglor, IsSampleLocation == true
// 2) เปลี่ยน genre → API ถูกเรียกด้วย genreIds ที่มี id นั้น
// 3) ตั้งรัศมี 3 ครั้งรัว ๆ → API ถูกเรียกครั้งเดียวด้วยค่าสุดท้าย
// 4) API ตอบ error → HasError == true และ Events ว่าง
```

- [ ] **Step 5: เขียน `RadarViewModel` ให้ผ่าน**

state: `Center`, `RadiusKm` (default 5), `Genres`, `SelectedGenre`, `Events`, `SelectedEvent`, `DetailSchedule`, `IsSampleLocation`; `SetRadiusAsync(double)` ทำ debounce 400ms ด้วย `CancellationTokenSource`; `OnAppearingAsync()` โหลด genres + events ครั้งแรก; `SelectEventAsync(RadarEvent?)` ตั้ง selected + โหลด schedule ของร้าน

- [ ] **Step 6: รันเทสต์ทั้งหมด**

Run: `dotnet test tests/Cozy.Mobile.Tests/Cozy.Mobile.Tests.csproj`
Expected: PASS (6 เดิม + 6 ใหม่ = 12, live tests skip)

- [ ] **Step 7: Commit**

```bash
git add src/mobile/Cozy.Mobile.Core tests/Cozy.Mobile.Tests
git commit -m "feat(mobile-core): radar client, location and map abstractions, view model"
```

---

### Task 8: Mobile Shared — MAUI location provider

**Files:**
- Create: `src/mobile/Cozy.Mobile.Shared/Location/MauiLocationProvider.cs`
- Modify: `src/mobile/Cozy.Mobile.Shared/DependencyInjection.cs`

**Interfaces:**
- Consumes: `ILocationProvider`, `Permissions.LocationWhenInUse`, `Geolocation.Default`
- Produces: `AddCozyMobile` ลงทะเบียน `ILocationProvider -> MauiLocationProvider` (singleton)

- [ ] **Step 1: เขียน provider**

ถ้า permission ไม่ถูก granted → `LocationResult(Denied, null)`; ถ้า `Geolocation` throw/ปิดอยู่ → `Unavailable`; สำเร็จ → `Granted` + `GeoPoint`

- [ ] **Step 2: build android**

Run: `dotnet build src/mobile/Cozy.User.App/Cozy.User.App.csproj -f net10.0-android`
Expected: BUILD SUCCEEDED (0 warning)

- [ ] **Step 3: Commit**

```bash
git add src/mobile/Cozy.Mobile.Shared
git commit -m "feat(mobile): maui location provider"
```

---

### Task 9: User App — radar screen (map, pins, sheet, detail)

**Files:**
- Modify: `src/mobile/Cozy.User.App/Cozy.User.App.csproj` (เพิ่ม PackageReference `MPowerKit.GoogleMaps` 4.0.0)
- Modify: `src/mobile/Cozy.User.App/Platforms/Android/AndroidManifest.xml` (API key placeholder)
- Modify: `src/mobile/Cozy.User.App/MauiProgram.cs` (ใช้ map handler + register VM)
- Modify: `src/mobile/Cozy.User.App/Features/Radar/RadarPage.xaml`
- Modify: `src/mobile/Cozy.User.App/Features/Radar/RadarPage.xaml.cs` (implement `IMapSurface`)
- Delete: `src/mobile/Cozy.User.App/Features/Radar/RadarViewModel.cs` (ย้ายไป Core แล้ว)

**Interfaces:**
- Consumes: `RadarViewModel`, `IMapSurface`, `MapPin`
- Produces: หน้าจอเรดาร์ตาม mock + `IMapSurface` implementation ผ่าน MPowerKit

- [ ] **Step 1: เพิ่ม package + manifest + MauiProgram**

`<PackageReference Include="MPowerKit.GoogleMaps" Version="4.0.0" />`; ใน manifest เพิ่ม
`<meta-data android:name="com.google.android.geo.API_KEY" android:value="REPLACE_WITH_KEY" />`; ใน `MauiProgram` เรียก `.UseMPowerKitGoogleMaps()` (ตาม README ของ lib)

- [ ] **Step 2: เขียน XAML**

`Grid` 4 แถว: header ("เรดาร์") / location + slider รัศมี / chips / แผนที่ + `CollectionView` sheet ด้านล่าง; เพิ่ม `Label` แจ้งเตือน + ปุ่ม retry เมื่อ error; ซ่อนแผนที่เมื่อ map ไม่พร้อม

- [ ] **Step 3: ผูก `IMapSurface` ใน code-behind**

`RadarPage : ContentPage, IMapSurface` — `SetPins` สร้าง pin จาก `MapPin` (icon = image URL), `SetRadius` วาด circle, `PinSelected` ยิง event กลับ VM; เรียก `vm.AttachMap(this)` ใน constructor

- [ ] **Step 4: build android**

Run: `dotnet build src/mobile/Cozy.User.App/Cozy.User.App.csproj -f net10.0-android`
Expected: BUILD SUCCEEDED

- [ ] **Step 5: ทดสอบบน emulator (manual, ต้องมี key + Play services)**

Run: `dotnet build src/mobile/Cozy.User.App/Cozy.User.App.csproj -f net10.0-android -t:Run`
Expected: แผนที่ขึ้น, pin 6 ตัว, ลากรัศมีแล้วผลเปลี่ยน, แตะ pin → detail + ตารางร้าน, ปฏิเสธ permission → ยังเห็นทองหล่อ

- [ ] **Step 6: Commit**

```bash
git add src/mobile/Cozy.User.App
git commit -m "feat(user-app): radar map, pins, sheet and detail"
```

---

### Task 10: Verification + docs

**Files:**
- Modify: `docs/04-mobile-setup.md`
- Modify: `docs/03-feature-map.md` (เพิ่ม slice Genres)
- Modify: `docs/02-adding-a-feature.md` (ถ้า genre/city pattern ใหม่ต้องอธิบาย)

- [ ] **Step 1: รันทุกชุดทดสอบ**

Run:
```
dotnet build Cozy.sln -c Release
tests\Cozy.Api.UnitTests\bin\Release\net10.0\Cozy.Api.UnitTests.exe
tests\Cozy.Architecture.Tests\bin\Release\net10.0\Cozy.Architecture.Tests.exe
tests\Cozy.Mobile.Tests\bin\Release\net10.0\Cozy.Mobile.Tests.exe
```
Expected: build 0 warning, ทุก suite PASS

- [ ] **Step 2: live API check**

Run: `dotnet run --project src/server/Cozy.Api` แล้ว
`GET /api/v1/genres` และ `GET /api/v1/radar?latitude=13.7400&longitude=100.5820&radiusKm=5`
Expected: genres 6 รายการ; radar คืน events ที่มี `priceFrom`/`distanceKm` ถูกต้อง

- [ ] **Step 3: อัปเดต docs + commit**

```bash
git add docs
git commit -m "docs: radar feature and genres slice"
```

## Self-Review

- Spec coverage: data model → Task 1–2; API contract → Task 3, 5, 6; mobile architecture/states → Task 7–9; testing → ทุก task; risks (key/Play services) → Task 9 step 5; migration → Task 2
- Type consistency: `RadarEvent` ใช้ชื่อเดียวกันใน Task 3/4/7; `MapPin`/`IMapSurface` ตรงกัน Task 7/9; `RadarDefaults.Thonglor` ใช้ Task 7/8
- Review Focus: ทุกข้อมีเทสต์ใน Task 4 (เวลา/genre/ราคา/ระยะ) และ Task 7 (denied/รัศมี debounce/error) ส่วน broken image เป็น UI fallback ใน Task 9
