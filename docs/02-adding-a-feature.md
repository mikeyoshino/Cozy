# Adding a feature

> โครงสร้าง v0.2: **2 projects** — `Cozy.Contracts` (สัญญาที่ mobile ใช้ร่วม) และ `Cozy.Server` (implementation)
> ทุก use case มี 2 โฟลเดอร์: contract อยู่ฝั่ง Contracts, ที่เหลืออยู่ฝั่ง Server

---

## 0. ก่อนเริ่ม

1. เลือก slice (โดเมน) — ถ้าเป็นโดเมนใหม่ เพิ่มโฟลเดอร์ทั้งสองฝั่ง
2. ตั้งชื่อ use case เป็น **กริยา + คำนาม** (`get-venue`, `check-in-ticket`)
3. ตัดสินใจว่าเป็น `Request` (อ่าน) หรือ `Command` (เขียน) — ทั้งคู่ใช้ชื่อ `<UseCase>Request`

## 1. สร้างโฟลเดอร์

```powershell
New-Item -ItemType Directory -Force "src/server/Cozy.Contracts/Features/<Slice>/<UseCase>"
New-Item -ItemType Directory -Force "src/server/Cozy.Server/Features/<Slice>/<UseCase>"
```

## 2. Contract — `Cozy.Contracts/Features/<Slice>/<UseCase>/<UseCase>.cs`

Request ถือ route ของตัวเอง, Response เป็น record ข้อมูล, validator อยู่ไฟล์เดียวกัน:

```csharp
namespace Cozy.Features.Venues.GetVenue;

public sealed record GetVenueRequest(Guid VenueId) : IRequest<Result<GetVenueResponse>>
{
  public const string RouteTemplate = "api/v1/venues/{venueId:guid}";
  public const string RouteName = "venues.get";

  /// <summary>path จริงที่ mobile เรียก</summary>
  public string Path => $"api/v1/venues/{VenueId}";
}

public sealed record GetVenueResponse(Guid Id, string Name, double Latitude, double Longitude);

public sealed class GetVenueValidator : AbstractValidator<GetVenueRequest>
{
  public GetVenueValidator() => RuleFor(request => request.VenueId).NotEmpty();
}
```

กฎ:
- `RouteTemplate` ใช้กับ `MapGet` ฝั่ง server, `Path` ใช้กับ HTTP client ฝั่ง mobile
- ห้ามอ้าง type จาก `Cozy.Server` (Contracts ต้องไม่มี EF/ASP.NET) — บังคับด้วย project reference + test
- ส่ง enum ของ domain ออกไปให้เป็น `string` แล้ว map ใน handler
- validator ทำได้แค่กฎของข้อมูล (ห้ามแตะ DB)

## 3. Error code ของ slice

ถ้ายังไม่มี ให้สร้าง `Cozy.Contracts/Features/<Slice>/<Slice>ErrorCode.cs`:

```csharp
namespace Cozy.Features.Venues;

public enum VenuesErrorCode
{
  [ApiError(404, "ไม่พบร้านที่ระบุ")] VenueNotFound = 1100,
  [ApiError(422, "ร้านต้องมีอย่างน้อยหนึ่งแนวเพลง")] GenreRequired = 1101
}
```

- ใช้ช่วงเลขตาม slice (Identity 1000s, Venues 1100s, Gigs 1200s, Tiketing 1500s, Marketplace 1600s)
- `ApiError(สถานะ HTTP, ข้อความไทย)` ใช้สร้าง error ให้ handler
- handler คืน `ApiError.From(VenuesErrorCode.VenueNotFound)` ได้เลย (implicit conversion เป็น `Result<T>`)

## 4. Handler — `Cozy.Server/Features/<Slice>/<UseCase>/<UseCase>Handler.cs`

```csharp
namespace Cozy.Features.Venues.GetVenue;

public sealed class GetVenueHandler(IVenueStore venueStore)
  : IRequestHandler<GetVenueRequest, Result<GetVenueResponse>>
{
  public async Task<Result<GetVenueResponse>> Handle(GetVenueRequest request, CancellationToken cancellationToken)
  {
    var venue = await venueStore.GetAsync(new VenueId(request.VenueId), cancellationToken);

    if (venue is null)
    {
      return ApiError.From(VenuesErrorCode.VenueNotFound);
    }

    return new GetVenueResponse(venue.Id.Value, venue.Name, venue.Latitude, venue.Longitude);
  }
}
```

กฎ:
- คืน `Result<T>`; business error ที่คาดไว้ → `ApiError.From(enum)`
- ห้ามใช้ `HttpContext`/`IResult` ใน handler (มี test ดัก) เพื่อให้เรียกจาก background job ได้
- 1 handler = save ครั้งเดียวตอนท้าย (ยกเว้นมีเหตุผล)

## 5. Endpoint — `Cozy.Server/Features/<Slice>/<UseCase>/<UseCase>Endpoint.cs`

```csharp
public sealed class GetVenueEndpoint : IEndpoint
{
  public void Map(IEndpointRouteBuilder app) =>
    app.MapGet(
        GetVenueRequest.RouteTemplate,
        async (Guid venueId, ISender sender, CancellationToken cancellationToken) =>
          (await sender.Send(new GetVenueRequest(venueId), cancellationToken)).ToHttpResult())
      .WithName(GetVenueRequest.RouteName)
      .WithTags("Venues")
      .AllowAnonymous();
}
```

- endpoint ถูก discovery อัตโนมัติ (`MapEndpoints()` scan `IEndpoint`) — ไม่ต้องแก้ `Program.cs`
- `ToHttpResult()` ใส่ envelope `{ success, code, data }` ให้เอง

## 6. Response envelope (ทุก endpoint เหมือนกัน)

```json
{ "success": true, "data": { } }
{ "success": false, "code": 1100, "message": "ไม่พบร้านที่ระบุ", "data": null }
```

- `success` = true → ไม่มี `code`
- validation error → `code: 100` + `errors: { field: [messages] }`
- 401 → `code: 101`, 403 → `code: 102`, 500 → `code: 500`

## 7. Entity / persistence (ถ้าแตะ schema)

1. entity ที่ slice root: `Cozy.Server/Features/<Slice>/<Noun>.cs` (ห้ามใส่ EF attribute — mapping อยู่ Configuration)
2. `.../<Noun>Configuration.cs` (Fluent API, snake_case อัตโนมัติจาก `SnakeCaseConvention`)
3. store: `.../I<Noun>Store.cs` + `.../<Noun>Store.cs`
4. เพิ่ม `DbSet` ใน `Cozy.Server/Persistence/CozyDbContext.cs` และลงทะเบียน store ใน `DependencyInjection.cs`

## Definition of done

- [ ] `dotnet build Cozy.sln` — 0 warning (warning = error)
- [ ] test ใหม่ผ่าน — `dotnet test` หรือรัน `tests/*/bin/Debug/net10.0/*.exe`
- [ ] `StructureTests` ผ่าน (มี contract folder + endpoint ครบ + handler ไม่แตะ HTTP)
- [ ] route อยู่ใน `api/v1/...` และมี `.WithName(...)`
- [ ] ถ้าแตะ schema: `dotnet ef migrations add <Name>` (ก่อนขึ้น environment ร่วม)
