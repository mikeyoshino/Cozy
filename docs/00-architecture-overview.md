> The customer Feed, Radar, booking screens and startup animation now use native MAUI. The Android emulator run covers the flows listed in the [device verification record](features/mobile-native-migration/DEVICE-VERIFICATION.md). iOS and real Stripe settlement still require verification. See the [native architecture](features/mobile-native-migration/ARCHITECTURE.md).


# Cozy — Architecture Overview (Draft v0.1)

> **⚠️ โครงสร้างเปลี่ยนแล้ว (v0.4):** 5 projects — `Cozy.Contracts` · `Cozy.Api` · `Cozy.Application` · `Cozy.Domain` · `Cozy.Infrastructure` — `Cozy.Api` (Controllers) · `Cozy.Application`
> (`<Slice>/<UseCase>/` + `Abstractions/`) · `Cozy.Domain` (entities) · `Cozy.Infrastructure`
> (`Persistence/` + repositories) พร้อม repository pattern
> เอกสารนี้ยังอธิบายเหตุผลและภาพรวมผลิตภัณฑ์ได้ แต่รายละเอียดโฟลเดอร์/การเพิ่มฟีเจอร์ให้ยึด
> [`docs/02-adding-a-feature.md`](02-adding-a-feature.md) และ [`docs/01-naming-conventions.md`](01-naming-conventions.md)

> เอกสารข้อเสนอสถาปัตยกรรม **ก่อนเริ่มสร้างโค้ด** จัดทำจากการอ่าน
> `TimeWarpEngineering/timewarp-architecture` (branch `master`, tree ล่าสุด) แล้วปรับให้เข้ากับ
> บริบทจริงของ Cozy: **mobile-only (.NET MAUI XAML), backend .NET 10, MediatR + FluentValidation**
>
> สถานะ: รออนุมัติ — ยังไม่มีการ scaffold โค้ด

---

## 1. สรุปสิ่งที่จะสร้าง

แพลตฟอร์ม nightlife 5 โดเมนหลัก + 2 กลุ่มผู้ใช้ (user / store) ผ่าน API เดียว:

| # | โดเมน | ความสามารถ |
|---|-------|------------|
| 1 | Feed | โพสต์จากร้านและผู้ใช้ รองรับข้อความ/รูป/วิดีโอ, like, comment |
| 2 | Radar | ค้นหาศิลปิน/ร้านตามรัศมี + กรองแนวเพลง, ดูตารางงานของแต่ละร้าน |
| 3 | Community | เพื่อน (จับคู่จากแนวเพลง, แชทได้ทันทีไม่ต้องแอด) + กรุ๊ปของแต่ละร้าน (โพสต์/จอย/ยืนยันไป) |
| 4 | Marketplace | ขายต่อตั๋ว **ราคาไม่เกินหน้าตั๋ว**, แพลตฟอร์มเป็นตัวกลาง (escrow + หลักฐานการโอน) |
| 5 | Profile | โปรไฟล์, ไบโอ, กริดรูป 9 ช่อง, โพสต์ข้อความ/รูป/วิดีโอ/GIF |

ระบบประกอบด้วย 3 ชิ้น:

```
Cozy.slnx
├─ Backend API        .NET 10 · Clean Architecture · MediatR · EF Core/PostgreSQL
├─ Mobile User App    .NET MAUI (XAML) — 5 แท็บตามโดเมน
└─ Mobile Store App   .NET MAUI (XAML) — จัดการร้าน/ตารางงาน/สแกนตั๋ว/โพสต์
```

---

## 2. หลักการออกแบบ 5 ข้อ

1. **ทุก use case = 1 โฟลเดอร์ (vertical slice)** — เปิดโฟลเดอร์เดียวเห็นครบทั้ง contract,
   handler, endpoint, validator โดยไม่ต้องกระโดดข้ามโฟลเดอร์ `Commands/` / `Queries/`
2. **Layer บังคับด้วย project reference ไม่ใช่ด้วยวินัย** — Domain ไม่มี reference ไปหา EF,
   Application ไม่เห็น Server; ถ้าเขียนผิด layer จะ compile ไม่ผ่าน
3. **ชื่อไฟล์บอก layer** — `<name>[-<function>]-<layer>.cs` ทำให้ทั้งคนและ CI ตรวจได้ว่าไฟล์
   ตกหล่นจาก layer ไหน (ไฟล์ที่ชื่อผิดจะไม่ถูก compile เข้า project ใดเลย = dead code เงียบ ๆ)
4. **Contract เดียวใช้ทั้ง server และ mobile** — MAUI อ้าง `Cozy.Contracts` ตรง ๆ ทำให้ URL,
   request, response ผิดแล้ว compile ไม่ผ่าน ดีกว่าเจอตอน runtime
5. **เพิ่มฟีเจอร์ = เพิ่มโฟลเดอร์ + ไฟล์ 3–4 ไฟล์** ไม่ต้องแตะไฟล์กลาง (ยกเว้น DI/route พิเศษ)

---

## 3. โครงสร้าง Solution

```
Cozy/
├─ Cozy.slnx
├─ global.json                         # SDK 10.0.404, rollForward=latestFeature
├─ Directory.Build.props               # nullable, warnings-as-errors, analyzers, LangVersion
├─ Directory.Packages.props            # central package management (pin ทุกเวอร์ชัน)
├─ .editorconfig
├─ compose.yaml                        # postgres+postgis, redis, minio, mailpit
├─ docs/
│  ├─ 00-architecture-overview.md      # เอกสารนี้
│  ├─ 01-naming-conventions.md
│  ├─ 02-adding-a-feature.md           # runbook 6 ขั้นตอน
│  └─ adr/                             # Architecture Decision Records
├─ scripts/
│  └─ new-feature.ps1                  # generator: สร้างโฟลเดอร์ + ไฟล์เปล่าตาม grammar
│
├─ src/server/                         # ── backend "family" (เทียบเท่า container-apps/api)
│  ├─ Directory.Build.props
│  ├─ Directory.Build.targets
│  ├─ msbuild/feature-membership.targets
│  ├─ features/                        # ★ โค้ดผลิตภัณฑ์ทั้งหมด
│  │  ├─ identity/  venues/  artists/  gigs/  radar/
│  │  ├─ feed/  community/  ticketing/  marketplace/
│  │  └─ profiles/  media/  notifications/
│  ├─ platform/                        # ★ โค้ด platform (ไม่ผูกกับ use case)
│  │  ├─ kernel/          entity-domain.cs, aggregate-root-domain.cs, guard-domain.cs, ...
│  │  ├─ http/            i-endpoint-server.cs, api-problem-contracts.cs, ...
│  │  ├─ validation/      validation-behavior-application.cs
│  │  ├─ persistence/     cozy-db-context-infrastructure.cs, outbox, migrations/
│  │  ├─ identity/        current-user-application.cs, jwt-token-*-infrastructure.cs
│  │  ├─ storage/         presigned-upload-*-infrastructure.cs
│  │  ├─ realtime/        chat-hub-server.cs
│  │  ├─ payments/        payment-gateway-*-infrastructure.cs
│  │  └─ notifications/   push-*-infrastructure.cs
│  └─ projects/                        # artifact = csproj + bootstrap เท่านั้น
│     ├─ Cozy.Contracts/               # glob **/*-contracts.cs
│     ├─ Cozy.Domain/                  # glob **/*-domain.cs
│     ├─ Cozy.Application/             # glob **/*-application.cs
│     ├─ Cozy.Infrastructure/          # glob **/*-infrastructure.cs
│     └─ Cozy.Server/                  # glob **/*-server.cs + program.cs
│
├─ src/mobile/                         # ── clients
│  ├─ Cozy.Mobile.Shared/              # API client, auth, design system, MVVM base
│  ├─ Cozy.User.App/                   # 5 แท็บ
│  └─ Cozy.Store.App/                  # 5 แท็บฝั่งร้าน
│
└─ tests/
   ├─ Cozy.Architecture.Tests/         # บังคับ layer + naming grammar
   ├─ Cozy.Server.UnitTests/           # validator + handler + domain
   ├─ Cozy.Server.IntegrationTests/    # WebApplicationFactory + Testcontainers
   └─ Cozy.Mobile.Tests/
```

**ทำไม layer project ถึงอยู่แยกจากโฟลเดอร์ฟีเจอร์:** csproj ของแต่ละ layer ใช้ glob ดึงไฟล์
จาก `features/` และ `platform/` ตาม *suffix ของชื่อไฟล์* ไม่ใช่ตาม path:

```xml
<!-- src/server/projects/Cozy.Contracts/Cozy.Contracts.csproj -->
<ItemGroup>
  <Compile Include="..\..\features\**\*.Contracts.cs" LinkBase="features" />
  <Compile Include="..\..\platform\**\*.Contracts.cs" LinkBase="platform" />
</ItemGroup>
```

ผลลัพธ์: ไฟล์ของ use case เดียวอยู่ติดกันบนดิสก์ (อ่านง่าย) แต่ยังถูก compile แยก layer
(บังคับทิศทาง dependency ได้) — และถ้าจะแยก slice เป็น assembly ทีหลัง ก็แค่แก้ glob
ไม่ต้องย้ายไฟล์ ไม่ต้องเปลี่ยน namespace

**ทิศทาง dependency (ห้ามวน):**

```
Domain ──► (ไม่มี dependency ภายนอก)
Contracts ──► (DTO/route/validator เท่านั้น ไม่มี ASP.NET)
Application ──► Domain, Contracts
Infrastructure ──► Application (+ Domain ทางอ้อม)
Server ──► Infrastructure, Application, Contracts
Mobile.* ──► Contracts เท่านั้น
```

---

## 4. กติกาการตั้งชื่อ (Naming)

### 4.1 ระดับ solution / project

| สิ่ง | กติกา | ตัวอย่าง |
|------|-------|----------|
| Solution | `<Product>.slnx` | `Cozy.slnx` |
| Backend layer | `Cozy.<Layer>` | `Cozy.Application`, `Cozy.Server` |
| Mobile | `Cozy.Mobile.<Area>` / `Cozy.<Role>.App` | `Cozy.Mobile.Shared`, `Cozy.User.App` |
| Test | `Cozy.<Scope>.Tests` | `Cozy.Server.UnitTests` |

### 4.2 ระดับ namespace

| Scope | Namespace | ตัวอย่าง |
|-------|-----------|----------|
| Slice root | `Cozy.Features.<Slice>` | `Cozy.Features.Venues` |
| Use case | `Cozy.Features.<Slice>.<UseCase>` | `Cozy.Features.Venues.GetVenue` |
| Platform | `Cozy.Platform.<Cluster>` | `Cozy.Platform.Persistence` |

> namespace ไม่ผูกกับชื่อ assembly และ **ไม่เปลี่ยนตามการย้ายโฟลเดอร์** (สำคัญเมื่อแยก module)

### 4.3 ระดับไฟล์

```
<TypeName>.<Layer>.cs
```

| ส่วน | ค่า | ตัวอย่าง |
|------|-----|----------|
| `TypeName` | PascalCase ตามชื่อ type หลักในไฟล์ (use case / aggregate / service) | `GetVenue`, `Venue`, `VenueStore` |
| `Layer` | `Contracts` \| `Domain` \| `Application` \| `Infrastructure` \| `Server` | `GetVenue.Contracts.cs` |

- ไฟล์ของ use case เดียวกันอยู่โฟลเดอร์เดียวกันทั้งหมด:
  `GetVenue.Contracts.cs`, `GetVenueHandler.Application.cs`, `GetVenueEndpoint.Server.cs`
- ไฟล์ bootstrap ของ project (`Program.cs`, `DependencyInjection.cs`, `GlobalUsings.cs`)
  ไม่อยู่ในกฎนี้ เพราะเป็นของ artifact ไม่ใช่ของ feature
- โฟลเดอร์ยังเป็น kebab-case (`get-venue/`) — โฟลเดอร์ไม่มีผลต่อการ compile ใช้เพื่อการอ่านของคน
- **ทำไมต้องมี suffix:** csproj ดึงไฟล์เข้า layer ด้วย glob `**/*.Application.cs`
  ถ้าเอา suffix ออก ไฟล์จะไม่ถูก compile เข้า project ไหนเลย → มี test
  `FeatureFileNameTests` ทำหน้าที่เป็น membership guard ดักไว้
- ทางเลือกถ้าไม่อยากมี suffix: ย้ายไฟล์เข้าโฟลเดอร์ตาม layer (`Contracts/`, `Application/`, …)
  แต่จะเสีย feature cohesion ที่เป็นจุดขายของสถาปัตยกรรมนี้

### 4.4 ระดับ type

| ชนิด | กติกา | ตัวอย่าง |
|------|-------|----------|
| Use case | static class ชื่อ use case, ข้างในมี `Query`/`Command`, `Response`, `Validator`, `Route` | `GetVenue.Query` |
| Handler | `<UseCase>Handler` | `GetVenueHandler` |
| Endpoint | `<UseCase>Endpoint` | `GetVenueEndpoint` |
| DTO (ขาออก) | `<Name>Dto` | `VenueDto`, `ArtistSummaryDto` |
| Aggregate | คำนามเอกพจน์ | `Venue`, `Gig`, `TicketOrder` |
| Typed id | `<Aggregate>Id` (readonly record struct) | `VenueId`, `TicketId` |
| Port (interface) | `I<Name>` | `IVenueStore`, `ICurrentUser`, `IPaymentGateway` |
| Request (ขาเข้า) | คำกริยา + คำนาม ในรูป `Query`/`Command` | `CreateVenue.Command` |
| MAUI page / vm | `<Name>Page`, `<Name>ViewModel` | `RadarPage`, `RadarViewModel` |
| Test | `<UseCase>Tests` / `<Type>Tests` | `GetVenueTests` |

### 4.5 ระดับ route / database

| สิ่ง | กติกา | ตัวอย่าง |
|------|-------|----------|
| Route prefix | `/api/v1` | `/api/v1/venues/{venueId:guid}` |
| Resource | พหูพจน์ kebab-case | `/venues`, `/ticket-orders` |
| Route name | `<resource>-<action>` (kebab) | `venues-get`, `tickets-check-in` (กลายเป็น OpenAPI `operationId`) |
| Table / column | snake_case พหูพจน์ (ใช้ `EFCore.NamingConventions`) | `venues`, `gig_artists`, `created_at` |
| Migration | `YYYYMMDDHHmm_<verb>_<subject>` (auto) | `20260110_1200_create_venues` |

### 4.6 ส่วนที่ตั้งใจต่างจาก TimeWarp (และเหตุผล)

| TimeWarp | Cozy | เหตุผล |
|----------|------|--------|
| DTO prefix `T` (`TWeatherForecast`) | suffix `Dto` (`VenueDto`) | อ่านเข้าใจทันที, grep `Dto` ได้ทุก wire shape; ไม่ชนกับ domain เพราะคนละ assembly |
| Blazor + TimeWarp.State | MAUI XAML + CommunityToolkit.Mvvm | TimeWarp.State ผูกกับ Blazor renderer |
| TimeWarp.Mediator + FastEndpoints (generate endpoint) | MediatR 12 + minimal API เขียนมือ | ตาม requirement; MediatR 12 เป็น Apache-2.0 (v13+ เป็น commercial license) |
| Jaribu + Shouldly | xUnit v3 + Shouldly | Jaribu เป็น internal framework, ecosystem แคบ |
| Aspire AppHost | docker compose | ลด moving parts ในเฟสแรก (Aspire เพิ่มได้ later) |
| ไฟล์ kebab-case (`get-venue-contracts.cs`) | PascalCase `<Type>.<Layer>.cs` | ตรงกับ convention ของ .NET/XAML, อ่านง่าย และยังบังคับ layer ได้ด้วย suffix |

---

## 5. Anatomy ของ 1 use case

ตัวอย่างจริง `features/venues/get-venue/` (3 ไฟล์):

```csharp
// ── get-venue-contracts.cs ─────────────────────────────────────────────
#region Purpose
// สัญญาของ use case: ดูรายละเอียดร้านเดียว
#endregion

namespace Cozy.Features.Venues.GetVenue;

public static class GetVenue
{
  public static class Route
  {
    public const string Pattern = "api/v1/venues/{venueId:guid}";
    public const string Name = "venues-get";
  }

  public sealed record Query(Guid VenueId) : IRequest<OneOf<Response, ApiProblem>>;

  public sealed record Response(VenueDto Venue);

  public sealed record VenueDto(
    Guid Id,
    string Name,
    string AddressLine,
    double Latitude,
    double Longitude,
    string? CoverUrl,
    IReadOnlyList<GenreDto> Genres);

  public sealed record GenreDto(Guid Id, string Name);

  public sealed class Validator : AbstractValidator<Query>
  {
    public Validator() => RuleFor(x => x.VenueId).NotEmpty();
  }
}
```

```csharp
// ── get-venue-handler-application.cs ───────────────────────────────────
namespace Cozy.Features.Venues.GetVenue;

public sealed class GetVenueHandler(IVenueStore venueStore)
  : IRequestHandler<GetVenue.Query, OneOf<GetVenue.Response, ApiProblem>>
{
  public async Task<OneOf<GetVenue.Response, ApiProblem>> Handle(
    GetVenue.Query request,
    CancellationToken cancellationToken)
  {
    var venue = await venueStore.FindAsync(new VenueId(request.VenueId), cancellationToken);
    if (venue is null)
    {
      return ApiProblem.NotFound("venue_not_found", "ไม่พบร้านที่ระบุ");
    }

    return new GetVenue.Response(venue.ToDto());
  }
}
```

```csharp
// ── get-venue-endpoint-server.cs ───────────────────────────────────────
namespace Cozy.Features.Venues.GetVenue;

public sealed class GetVenueEndpoint : IEndpoint
{
  public void Map(IEndpointRouteBuilder app) =>
    app.MapGet(GetVenue.Route.Pattern, async (
        Guid venueId,
        ISender sender,
        CancellationToken cancellationToken) =>
      {
        var result = await sender.Send(new GetVenue.Query(venueId), cancellationToken);
        return result.Match(
          response => Results.Ok(response),
          problem => problem.ToResult());
      })
      .WithName(GetVenue.Route.Name)
      .WithTags("Venues")
      .RequireAuthorization();
}
```

**กฎการวางไฟล์**

- ทุก operation มีโฟลเดอร์ของตัวเองเสมอ (แม้จะมีแค่ 2 ไฟล์)
- ไฟล์ที่ใช้ร่วมหลาย operation (DTO กลาง, store port, entity config) อยู่ที่ **root ของ slice**
- ห้ามมีโฟลเดอร์ `Commands/`, `Queries/`, `Handlers/` — นั่นคือการจัดกลุ่มตาม "ชนิดข้อความ"
  ไม่ใช่ตาม use case

---

## 6. MediatR + FluentValidation wiring

### 6.1 การ register (ครั้งเดียว ใน `Cozy.Server/program.cs`)

```csharp
builder.Services.AddMediatR(configuration =>
{
  configuration.RegisterServicesFromAssemblyContaining<GetVenueHandler>();
  configuration.AddOpenBehavior(typeof(LoggingBehavior<,>));
  configuration.AddOpenBehavior(typeof(ValidationBehavior<,>));   // ต้องอยู่หลัง Logging
  configuration.AddOpenBehavior(typeof(TransactionBehavior<,>));
});

// validator อยู่ใน assembly ของ contracts (อยู่ข้าง request)
builder.Services.AddValidatorsFromAssemblyContaining<GetVenue>(includeInternalTypes: true);
```

### 6.2 Validation behavior

```csharp
// ── platform/validation/validation-behavior-application.cs ──────────────
public sealed class ValidationBehavior<TRequest, TResponse>
  (IEnumerable<IValidator<TRequest>> validators)
  : IPipelineBehavior<TRequest, TResponse>
  where TRequest : notnull
{
  public async Task<TResponse> Handle(
    TRequest request,
    RequestHandlerDelegate<TResponse> next,
    CancellationToken cancellationToken)
  {
    if (!validators.Any())
    {
      return await next();
    }

    var context = new ValidationContext<TRequest>(request);
    var results = await Task.WhenAll(validators.Select(v => v.ValidateAsync(context, cancellationToken)));
    var failures = results.SelectMany(r => r.Errors).Where(f => f is not null).ToList();

    if (failures.Count != 0)
    {
      throw new CozyValidationException(failures);
    }

    return await next();
  }
}
```

### 6.3 Error handling (สัญญาเดียวทั้งระบบ)

| กรณี | กลไก | HTTP |
|------|------|------|
| input ผิดรูป/ผิดกฎ | `CozyValidationException` → `IExceptionHandler` | 400 `ValidationProblemDetails` |
| business rule ที่คาดไว้ (ไม่พบร้าน, ตั๋ว sold out, ราคาเกินหน้าตั๋ว) | คืน `ApiProblem` arm | ตาม `ApiProblem.Status` |
| domain invariant ถูกทำให้พัง (bug) | `DomainException` | 409 + log error |
| ไม่ได้ล็อกอิน / ไม่มีสิทธิ์ | JWT + policy | 401 / 403 |
| ที่เหลือ | global handler | 500 + trace id |

`ApiProblem` เป็น record ธรรมดา **ไม่มี dependency ต่อ ASP.NET** (จึงอยู่ใน `Cozy.Contracts`
ให้ MAUI ใช้ deserialize ได้) — การแปลงเป็น `IResult` อยู่ฝั่ง `Cozy.Server`

### 6.4 Endpoint discovery

```csharp
// ── platform/http/endpoint-extensions-server.cs ────────────────────────
public static class EndpointExtensions
{
  public static IEndpointRouteBuilder MapEndpoints(this IEndpointRouteBuilder app)
  {
    foreach (var endpoint in typeof(IEndpoint).Assembly.InstantiateAll<IEndpoint>())
    {
      endpoint.Map(app);
    }
    return app;
  }
}
```

> เมื่อ slice เยอะขึ้น (50+) การ scan ทุก assembly ทุก request ไม่มีต้นทุนตอน runtime
> (ทำครั้งเดียวตอน startup) — ไม่ต้องกังวลเรื่อง performance

---

## 7. Domain model & ข้อมูล

### 7.1 Aggregate หลัก

| Aggregate | Id | หมายเหตุ |
|-----------|----|----------|
| `User` | `UserId` | role: `user` \| `store` \| `admin`; เบอร์โทรเป็น identity หลัก |
| `UserProfile` | `UserId` | bio, avatar, กริด 9 ช่อง (อ้าง `MediaAsset`) |
| `Venue` | `VenueId` | พิกัด `geography(Point,4326)`, genres, opening hours, เจ้าของ |
| `Artist` | `ArtistId` | เดี่ยว/วง, genres, followers |
| `Gig` | `GigId` | ศิลปิน + ร้าน + ช่วงเวลา (ตารางงาน) |
| `Post` | `PostId` | จาก user หรือ venue, media หลายชิ้น, target (feed/group/profile) |
| `Group` | `GroupId` | ผูกกับ venue, membership, group posts |
| `ChatThread` | `ChatThreadId` | 1:1 ระหว่าง user (จับคู่จาก genre ไม่ต้องแอดเพื่อน) |
| `TicketType` | `TicketTypeId` | ราคาหน้าตั๋ว, โควตา, ผูกกับ gig |
| `TicketOrder` | `TicketOrderId` | การซื้อ → ออก `Ticket` |
| `Ticket` | `TicketId` | QR หมุนรหัส, สถานะใช้แล้ว/โอนได้ |
| `Listing` | `ListingId` | ขายต่อ: ราคา **≤ ราคาหน้าตั๋ว** (บังคับใน domain) |
| `ListingOrder` | `ListingOrderId` | escrow: `Reserved → Paid → Transferred → Completed` |

### 7.2 State machine ที่ต้องเขียนเป็น domain (ไม่ใช่ if กระจัดกระจาย)

```
Ticket:        Issued ──► CheckedIn
                  └────► Listed ──► Transferred
Listing:       Draft ──► Active ──► Reserved ──► Paid ──► Transferred ──► Completed
                                     │            │
                                     └─ Expired   └─ Disputed ──► Refunded / Released
TicketOrder:   Pending ──► Paid ──► Issued
                  └──────► Cancelled / Expired
```

Escrow flow (ตามโจทย์): ผู้ซื้อจ่าย → ระบบถือเงิน → ผู้ขายส่งมอบ/นัดรับ → อัปโหลดหลักฐาน
→ ผู้ซื้อ/anonymous confirm → ระบบปล่อยเงินให้ผู้ขาย (หัก fee) → ปิดออเดอร์
ถ้าไม่ confirm ภายใน N วัน → auto-release; ถ้า dispute → เข้าคิว ops

### 7.3 Database

- PostgreSQL 17 + **PostGIS** (radar: `ST_DWithin` บน geography)
- EF Core 10 + `Npgsql.EntityFrameworkCore.PostgreSQL` + `EFCore.NamingConventions` (snake_case)
- `IDbContextTransaction` ต่อ command ผ่าน `TransactionBehavior` (เฉพาะ `ICommand`)
- **Outbox pattern**: domain event → `outbox_messages` → background dispatcher → push/feed fan-out
  (กัน event หายเมื่อ DB commit สำเร็จแต่ send ไม่สำเร็จ)
- Read model สำหรับ feed/radar ใช้ query projection ตรง (ไม่ต้องมี repository ซับซ้อน)
- Search เฟสแรก: Postgres FTS (`tsvector` + GIN); ค่อยย้าย Meilisearch เมื่อต้อง typo-tolerant

---

## 8. API surface (v1)

| Slice | ตัวอย่าง use case |
|-------|--------------------|
| `identity` | `request-otp`, `verify-otp`, `refresh-token`, `sign-out`, `get-me`, `delete-account` |
| `profiles` | `get-profile`, `update-profile`, `get-profile-gallery` |
| `venues` | `create-venue`, `update-venue`, `get-venue`, `list-venues`, `get-venue-schedule` |
| `artists` | `create-artist`, `get-artist`, `follow-artist`, `list-artists` |
| `gigs` | `create-gig`, `update-gig`, `cancel-gig`, `list-gigs` |
| `radar` | `search-radar` (lat, lng, radiusKm, genreIds, date range) |
| `feed` | `create-post`, `get-feed`, `get-post`, `like-post`, `add-comment`, `list-comments` |
| `community` | `get-suggested-friends`, `list-threads`, `send-message`, `create-group`, `join-group`, `rsvp-attendance`, `create-group-post` |
| `ticketing` | `create-ticket-type`, `purchase-ticket`, `get-my-tickets`, `check-in-ticket`, `cancel-ticket` |
| `marketplace` | `create-listing`, `list-listings`, `buy-listing`, `submit-payment-proof`, `confirm-receipt`, `release-payout`, `open-dispute` |
| `media` | `request-upload`, `complete-upload` |
| `notifications` | `register-device`, `list-notifications`, `mark-read` |

Realtime (SignalR): `/hubs/chat` (ข้อความ), `/hubs/notifications` (push badge)
— เฟสแรก single instance ไม่ต้องมี Redis backplane

---

## 9. Mobile (MAUI XAML)

### 9.1 โครงสร้าง

```
src/mobile/
├─ Cozy.Mobile.Shared/
│  ├─ Api/           icozy-api.cs (Refit), cozy-api-client.cs, api-result.cs
│  ├─ Auth/          session-service.cs, secure-token-store.cs, bearer-handler.cs
│  ├─ Design/        colors.xaml, styles.xaml, tokens.xaml, fonts/
│  ├─ Controls/      avatar-view.xaml, media-grid.xaml, genre-chip.xaml
│  ├─ Mvvm/          base-view-model.cs, i-navigator.cs
│  └─ Realtime/      chat-client.cs
│
├─ Cozy.User.App/
│  ├─ Features/
│  │  ├─ Feed/        FeedPage.xaml + FeedViewModel.cs + Components/PostCard.xaml
│  │  ├─ Radar/       RadarPage.xaml + RadarViewModel.cs + Components/ArtistPin.xaml
│  │  ├─ Community/   Friends/, Groups/
│  │  ├─ Marketplace/ ListingListPage, ListingDetailPage, CheckoutPage
│  │  └─ Profile/     ProfilePage, EditProfilePage, GalleryPage
│  ├─ AppShell.xaml   (TabBar 5 แท็บ)
│  └─ MauiProgram.cs
│
└─ Cozy.Store.App/
   ├─ Features/
   │  ├─ Dashboard/   ยอดขาย/ตั๋วคงเหลือ
   │  ├─ Schedule/    จัดการ gig + lineup
   │  ├─ Scan/        สแกน QR ตั๋ว (Camera.MAUI)
   │  ├─ Posts/       โพสต์จากร้าน
   │  └─ Venue/       ข้อมูลร้าน, hours, genre
   └─ MauiProgram.cs
```

### 9.2 หลักการฝั่ง mobile

- **MVVM** ด้วย `CommunityToolkit.Mvvm` (source generator `[ObservableProperty]`, `[RelayCommand]`)
- **DI** ผ่าน `MauiProgram` → constructor injection ทุกหน้า; Shell routing ผูก route กับ type
- **API client**: Refit interface ที่ใช้ route constants จาก `Cozy.Contracts`
  (`[Get(GetVenue.Route.Pattern)]`) → route เปลี่ยนแล้ว client พังตอน compile
- **Token**: access 15 นาที + refresh 30 วัน (rotating) เก็บใน `SecureStorage`
  `BearerHandler` แนบ token และ refresh แบบ single-flight เมื่อเจอ 401
- **Error → UI**: `ApiProblem` แปลงเป็นข้อความไทยกลางที่ `ErrorPresenter` (ไม่กระจาย string)
- **Offline เฟสแรก**: cache หน้าล่าสุดด้วย `Preferences`/ไฟล์ JSON; ค่อยเพิ่ม SQLite เมื่อจำเป็น
- **Media**: ถ่าย/เลือก → presigned PUT ขึ้น R2/S3 → ส่ง `complete-upload` → ได้ `MediaAssetId`
- **Trimming/AOT**: เปิด `PublishTrimmed` บน release; ระวัง Refit/JSON source-gen
  (ใช้ `System.Text.Json` source generator เสมอ)

---

## 10. Cross-cutting infra

| เรื่อง | เลือก | หมายเหตุ |
|--------|-------|----------|
| AuthN | JWT (HS256/RS256) + refresh rotation | OTP เบอร์โทรเป็น primary (ตลาดไทย), email fallback |
| AuthZ | Policy + `ICurrentUser` | role `user`/`store`/`admin`; store ต้องเป็นเจ้าของ venue |
| Media | Cloudflare R2 (S3-compatible) + presigned PUT | รูปย่อด้วย ImageSharp ตอน complete; วิดีโอ → Cloudflare Stream |
| Push | FCM (Android) + APNs (iOS) | ผ่าน `IPushSender` port |
| Payment | PSP ไทย (Opn/2C2P) + PromptPay QR | **ห้ามถือเงินเอง** ถ้าไม่มี license (ดูความเสี่ยง) |
| Observability | `ILogger` + OpenTelemetry to self-hosted Grafana | `/health/live`, `/health/ready`, [telemetry architecture](observability/architecture.md) |
| API docs | OpenAPI + Scalar UI (`/scalar`) | dev only |
| Rate limit | `RateLimiter` ต่อ user/IP | กัน spam แชท/โพสต์ (จุดเสี่ยงของ community) |
| Moderation | คิวรีวิว + report/block | จำเป็นตาม PDPA/พ.ร.บ.คอมพ์ |

---

## 11. Dev infra & CI

```yaml
# compose.yaml (ย่อ)
services:
  postgres:  postgis/postgis:17-3.5     # :5432
  redis:     redis:7                     # :6379 (cache + future backplane)
  minio:     minio/minio                 # :9000 (S3-compatible แทน R2 ในเครื่อง)
  mailpit:   axllent/mailpit             # :8025 (ดู OTP/อีเมลทดสอบ)
```

```powershell
docker compose up -d
dotnet ef database update -p src/server/Cozy.Api
dotnet run --project src/server/Cozy.Api      # https://localhost:7xxx
```

CI (GitHub Actions):

1. `build` — restore, `dotnet build -c Release` (warnings = errors), `dotnet format --verify-no-changes`
2. `test` — unit + architecture (เร็ว) → integration (Testcontainers postgis)
3. `mobile` — `dotnet workload install maui-android` + `dotnet build -f net10.0-android` (windows runner)
4. `docker` — build API image (เฉพาะ main)

> iOS build ต้องใช้ macOS runner — ยังไม่ทำในเฟสแรก (พัฒนา/ทดสอบ Android ก่อน)

---

## 12. Feature map: 5 แท็บ → slice → ตาราง

| แท็บ | Slices | ตารางหลัก |
|------|--------|-----------|
| Feed | `feed`, `media`, `profiles` | `posts`, `post_media`, `comments`, `reactions` |
| Radar | `radar`, `venues`, `artists`, `gigs` | `venues`, `artists`, `gigs`, `genres`, `venue_genres` |
| Community | `community`, `feed` | `chat_threads`, `messages`, `groups`, `group_members`, `rsvps` |
| Marketplace | `marketplace`, `ticketing` | `listings`, `listing_orders`, `payment_proofs`, `disputes` |
| Profile | `profiles`, `feed`, `media` | `user_profiles`, `follows`, `posts` |

---

## 13. Roadmap (เรียงตาม dependency ไม่ใช่เวลา)

| Phase | ได้อะไร | เกณฑ์ผ่าน |
|-------|---------|-----------|
| **P0 Foundation** | solution + layer + glob + MediatR/FV pipeline + 1 slice ตัวอย่าง (`venues/get-venue`) + EF/Postgres + compose + CI + MAUI 2 shell | `dotnet build` 0 warning, unit + integration test ผ่าน, ยิง API จริงได้ |
| **P1 Discovery** | identity (OTP), profiles, venues, artists, gigs, radar (PostGIS), feed อ่าน | ผู้ใช้สมัคร → หาร้านในรัศมี → ดูตารางงานได้ |
| **P2 Social** | feed เขียน (media), เพื่อน+แชท (SignalR), กรุ๊ป+RSVP | แชท 2 เครื่องเห็นกัน, โพสต์รูป/วิดีโอได้ |
| **P3 Commerce** | ticketing, QR หมุนรหัส, store scan, payment | ซื้อตั๋ว → สแกนเข้าได้ → ตั๋วใช้ซ้ำไม่ได้ |
| **P4 Resale** | listing, escrow, หลักฐานโอน, dispute, payout | ขายต่อครบวงจร + เงินออกผู้ขาย |
| **P5 Hardening** | moderation, push, analytics, store release, PDPA export/delete | ขึ้น store ได้ |

---

## 14. ความเสี่ยงที่ต้องตัดสินใจก่อน (ไม่ใช่เรื่องโค้ด)

| # | ความเสี่ยง | ระดับ | แนวทาง |
|---|-----------|-------|---------|
| R1 | **Escrow = ถือเงินแทนผู้อื่น** อาจเข้าข่ายธุรกิจ e-Money (ธปท.) | 🔴 สูง | ใช้ PSP ที่รองรับ marketplace split/delayed payout ให้ PSP ถือเงิน; ที่ปรึกษากฎหมายก่อน launch |
| R2 | ขายตั๋วต่อ: ราคาเกินหน้า, ตั๋วปลอม, โอนซ้ำ | 🟠 | บังคับ `price ≤ faceValue` ใน domain, QR หมุนรหัส + one-time check-in, ระงับ listing ที่น่าสงสัย |
| R3 | UGC (รูป/วิดีโอ) + PDPA | 🟠 | คิว moderation, report/block, consent, data export/delete, เก็บ log 90 วัน |
| R4 | แชทไม่ต้องแอดเพื่อน → spam/คุกคาม | 🟠 | rate limit, ต้องมี genre ร่วม, block/report, จำกัดข้อความแรก |
| R5 | วิดีโอ/รูป ต้นทุน storage + egress | 🟡 | จำกัดขนาด/ความยาว, transcode เป็น 720p, CDN |
| R6 | 2 แอป = 2 รอบ store review + งาน maintain | 🟡 | ถ้าอยากเร็ว: 1 แอป + role switch (ดูข้อ 15) |
| R7 | MAUI tooling/hot reload maturity | 🟡 | ใช้ stable MAUI 10, ทดสอบบน Android เครื่องจริงตั้งแต่ P0 |
| R8 | MediatR v13 เป็น commercial license | 🟢 | pin 12.x (Apache-2.0) จนกว่าจะตัดสินใจซื้อ |

---

## 15. สิ่งที่ขออนุมัติ

1. โครงสร้าง solution และ layer ตามข้อ 3
2. กติกาการตั้งชื่อตามข้อ 4 (รวมส่วนที่ต่างจาก TimeWarp ตามข้อ 4.6)
3. MediatR 12 + FluentValidation + `OneOf<Response, ApiProblem>` + minimal API endpoint
   ต่อ use case ตามข้อ 5–6
4. **รูปแบบแอปมือถือ**: 2 แอป (User + Store) แชร์ `Cozy.Mobile.Shared` — หรือ prefer 1 แอป
   สลับ role (เร็วกว่าเรื่อง release แต่ UX ปนกัน)
5. ชื่อผลิตภัณฑ์/namespace `Cozy` (ตามชื่อ repository) — เปลี่ยนได้ถ้ามีชื่อแบรนด์แล้ว

อนุมัติแล้วผมจะเริ่ม P0: scaffold ทั้ง solution ให้ build ผ่าน + slice ตัวอย่าง 1 ชุด +
compose + CI + MAUI shell ทั้งสองแอป
