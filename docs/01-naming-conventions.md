# Naming conventions

> **⚠️ อัปเดต (v0.2):** ไม่มี filename suffix routing แล้ว — โครงสร้างเหลือ `Cozy.Contracts` + `Cozy.Api`
> และไฟล์ชื่อ PascalCase ธรรมดา (`GetVenue.cs`, `GetVenueHandler.cs`, `GetVenueEndpoint.cs`)
> ตาราง case matrix ยังใช้ได้ทั้งหมด ส่วน §2 ให้ยึด [`docs/02-adding-a-feature.md`](02-adding-a-feature.md)

เอกสารนี้เป็น **แหล่งอ้างอิงเดียว** เรื่องตัวพิมพ์และรูปแบบชื่อ ถ้าโค้ดกับเอกสารขัดกัน ให้ยึดเอกสารนี้
แล้วแก้โค้ด (หรือขอแก้เอกสารพร้อมเหตุผล)

---

## 1. Case matrix — ตัวพิมพ์ของแต่ละสิ่ง

| สิ่งที่ตั้งชื่อ | รูปแบบ | ตัวอย่าง | เหตุผล |
|----------------|--------|----------|--------|
| Solution | PascalCase | `Cozy.sln` | ตรงกับชื่อผลิตภัณฑ์ |
| Project / assembly | **PascalCase** | `Cozy.Application`, `Cozy.Mobile.Shared` | .NET ใช้ชื่อ assembly เป็น identity; root namespace default มาจากชื่อ project; NuGet id เป็น PascalCase |
| Namespace | PascalCase, คั่นด้วย `.` | `Cozy.Features.Venues.GetVenue` | ตามภาษาศาสตร์ของ C# |
| Type (class/record/enum/interface) | PascalCase | `Venue`, `GetVenueHandler`, `IVenueStore` | มาตรฐาน C# |
| Member (method/property/event) | PascalCase | `ChangeGenres`, `IsActive` | มาตรฐาน C# |
| Local variable / parameter | camelCase | `ticketType`, `venueId` | มาตรฐาน C# |
| Private field | `_camelCase` หรือ primary ctor parameter | `_domainEvents` | มาตรฐาน C# |
| **ชื่อไฟล์** | **PascalCase** + layer suffix | `GetVenueHandler.Application.cs` | ตามที่ทีมกำหนด — ดู §2 |
| **ชื่อโฟลเดอร์** | kebab-case | `features/venues/get-venue/` | โฟลเดอร์ไม่มีผลต่อ compile; kebab อ่านง่ายบนทุก OS |
| Route (URL) | kebab-case | `/api/v1/ticket-orders/{id:guid}` | URL convention |
| JSON property | camelCase | `{"venueId": "..."}` | `System.Text.Json` default |
| Database table / column | snake_case | `ticket_orders`, `created_at` | PostgreSQL convention |
| Enum member | PascalCase | `TicketStatus.CheckedIn` | มาตรฐาน C# |
| Const | PascalCase | `Route.Pattern` | มาตรฐาน C# |
| Environment variable | UPPER_SNAKE | `COZY_JWT__KEY` | มาตรฐาน OS/container |
| Docker image / compose service | lowercase-kebab | `cozy-postgres` | Docker บังคับ lowercase |
| MAUI XAML | `PascalCase.xaml` + code-behind | `RadarPage.xaml`, `RadarPage.xaml.cs` | `x:Class` ผูกกับชื่อ type |

### ทำไม project ไม่ใช่ camelCase

ถ้าตั้ง project เป็น `cozy.application`:

1. assembly name = `cozy.application` → `using cozy.application;` ขัดกับ C# ที่ convention คือ PascalCase
2. root namespace default จะกลายเป็น `cozy` ทั้งที่ type ทุกตัวเป็น PascalCase
3. NuGet package id / MSBuild property / target name ทั้ง ecosystem ถือว่า PascalCase เป็นมาตรฐาน
4. เครื่องมือ (Rider, VS, analyzers, template engines) สร้างชื่อจากชื่อ project ตรง ๆ

camelCase ใช้กับ **member, parameter, local variable และ JSON** เท่านั้น

---

## 2. ชื่อไฟล์: `<TypeName>.<Layer>.cs`

```
GetVenue.Contracts.cs            static class GetVenue  (Query/Response/Validator/Route)
GetVenueHandler.Application.cs   class GetVenueHandler
GetVenueEndpoint.Server.cs       class GetVenueEndpoint
Venue.Domain.cs                  class Venue (aggregate)
VenueStore.Infrastructure.cs     class VenueStore
IVenueStore.Application.cs       interface IVenueStore
```

| Layer | glob ใน csproj | ไฟล์ที่อยู่ชั้นนี้ |
|-------|----------------|-------------------|
| `Contracts` | `**/*.Contracts.cs` | request/response/DTO/route/validator |
| `Domain` | `**/*.Domain.cs` | aggregate, typed id, value object, domain exception |
| `Application` | `**/*.Application.cs` | handler, port (interface), pipeline behavior |
| `Infrastructure` | `**/*.Infrastructure.cs` | EF configuration, store implementation, external adapters |
| `Server` | `**/*.Server.cs` | endpoint, hub, host adapter, bootstrap |

**ส่วนที่ไม่อยู่ในกฎ** (bootstrap ของ artifact): `Program.cs`, `DependencyInjection.cs`, `GlobalUsings.cs`,
`appsettings*.json` — ไฟล์เหล่านี้อยู่ในโฟลเดอร์ project ไม่ใช่ `features/` หรือ `platform/`

> ถ้าลบ suffix ออก ไฟล์จะไม่ถูก compile เข้า project ใดเลย (เงียบ ๆ) — `tests/Cozy.Architecture.Tests/FeatureFileNameTests.cs`
> ทำหน้าที่เป็น membership guard และจะ fail build

---

## 3. เรื่อง "Core layer"

**สรุป: ไม่มี project ชื่อ `Cozy.Core`** — เพราะ `Domain` + `Application` *คือ* core อยู่แล้ว
และเราเก็บมันแยกเป็นสอง project ด้วยเหตุผลด้าน compiler

| ทางเลือก | ข้อดี | ข้อเสีย |
|----------|-------|----------|
| **A. แยก `Cozy.Domain` + `Cozy.Application`** (เลือกใช้) | compiler บังคับว่า Domain ไม่มี dependency ภายนอกเลย; handler อยู่คนละที่กับ entity ชัดเจน | มี 2 project แทน 1 |
| B. รวมเป็น `Cozy.Core` | project น้อยลง, ชื่อคุ้นหูจาก template หลายตัว | Domain จะเห็น MediatR/FluentValidation ปนกัน; บังคับกฎ "domain บริสุทธิ์" ไม่ได้ |
| C. รวมทุกอย่างเป็น `Cozy.Api` project เดียว | เริ่มเร็วที่สุด | ไม่มี layer boundary; refactor ยากเมื่อทีมโต |

**สรุปสุดท้ายที่เลือกใช้ (v0.4): 5 projects** — `Cozy.Contracts` (request/response/validator/error code), `Cozy.Api` (Controllers), `Cozy.Application`
(`<Slice>/<UseCase>/` + `Abstractions/`), `Cozy.Domain` (`<Slice>/<Entity>.cs`) และ
`Cozy.Infrastructure` (`Persistence/` + repositories) — layer บังคับด้วย project reference
ครบทุกชั้น และมี repository pattern ตาม `docs/02-adding-a-feature.md`

**จะเพิ่ม `SharedKernel` เมื่อไร:** เมื่อมี *consumer ที่สาม* (เช่น mobile ต้องใช้ typed id หรือ
`PagedResult` ร่วมกับ server) ค่อยแยก `Cozy.SharedKernel` ออกมา — ตอนนี้ primitives อยู่ใน
`platform/kernel/*.Domain.cs` ซึ่ง compile เข้า `Cozy.Domain` และเพียงพอแล้ว

---

## 4. ชื่อ type ในแต่ละ layer

| Layer | ลงท้าย / ขึ้นต้นด้วย | ตัวอย่าง |
|-------|----------------------|----------|
| Contracts | static class ชื่อ use case; `Query`/`Command`, `Response`, `Dto`, `Validator`, `Route` | `SearchRadar.Query`, `VenuePinDto` |
| Application | `Handler`, `Behavior`, `I…Store`, `I…Service` | `CreateVenueHandler`, `ValidationBehavior` |
| Domain | คำนามเอกพจน์; `…Id`; `…Exception` | `TicketOrder`, `ListingId`, `DomainException` |
| Infrastructure | `…Store`, `…Configuration`, `…Service` | `VenueStore`, `ListingConfiguration` |
| Server | `…Endpoint`, `…Hub`, `…Handler` (auth) | `GetVenueEndpoint` |
| Mobile | `…Page`, `…ViewModel`, `…Service` | `RadarPage`, `RadarViewModel` |
