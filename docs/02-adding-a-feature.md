# Adding a feature

> ทุก use case ใหม่ = 1 โฟลเดอร์ + 3 ไฟล์ ไม่ต้องแก้ไฟล์กลาง
> อ้างอิงตัวอย่างจริง: `src/server/features/venues/get-venue/`

---

## 0. ก่อนเริ่ม

1. เลือก slice (โดเมน) — ถ้าเป็นโดเมนใหม่ ให้สร้าง `features/<slice>/`
2. ตั้งชื่อ use case เป็น **กริยา + คำนาม** เช่น `create-venue`, `check-in-ticket`, `buy-listing`
3. ตัดสินใจว่า operation นี้ *อ่าน* (`Query`) หรือ *เขียน* (`Command`)

## 1. สร้างโฟลเดอร์

```powershell
New-Item -ItemType Directory -Force "src/server/features/<slice>/<use-case>"
```

## 2. Contracts — `<UseCase>.Contracts.cs`

ใส่ทุกอย่างที่ผูกกับ request ไว้ในไฟล์เดียว:

```csharp
namespace Cozy.Features.Venues.CreateVenue;

public static class CreateVenue
{
  public static class Route
  {
    public const string Pattern = "api/v1/venues";
    public const string Name = "venues.create";
  }

  public sealed record Command(string Name, double Latitude, double Longitude, IReadOnlyList<Guid> GenreIds)
    : IRequest<Result<Response>>;

  public sealed record Response(Guid VenueId);

  public sealed class Validator : AbstractValidator<Command>
  {
    public Validator()
    {
      RuleFor(command => command.Name).NotEmpty().MaximumLength(160);
      RuleFor(command => command.Latitude).InclusiveBetween(-90, 90);
    }
  }
}
```

กฎ:
- `Route.Pattern` ขึ้นต้นด้วย `api/v1/` และใช้ `{id:guid}` ไม่ใช่ `{id}`
- `Response`/`Dto` ห้ามอ้าง type จาก `Cozy.Domain` (contracts อยู่ชั้นนอกสุด)
- ถ้าต้องส่ง enum ของ domain ออกไป ให้ส่งเป็น `string` แล้ว map ใน handler
- validator อยู่ในไฟล์เดียวกับ request เสมอ

## 3. Handler — `<UseCase>Handler.Application.cs`

```csharp
public sealed class CreateVenueHandler(IVenueStore venueStore, ICurrentUser currentUser, IUnitOfWork unitOfWork)
  : IRequestHandler<CreateVenue.Command, Result<CreateVenue.Response>>
{
  public async Task<Result<CreateVenue.Response>> Handle(CreateVenue.Command command, CancellationToken cancellationToken)
  {
    var venue = Venue.Create(command.Name, ..., currentUser.UserId, command.GenreIds);
    venueStore.Add(venue);
    await unitOfWork.SaveChangesAsync(cancellationToken);
    return new CreateVenue.Response(venue.Id.Value);
  }
}
```

กฎ:
- คืน `Result<T>`; ความผิดพลาดที่ *คาดไว้* ให้ `return ApiProblem.NotFound(...)` (มี implicit conversion)
- ความผิดพลาดที่ *ไม่ควรเกิด* (invariant พัง) ปล่อย `DomainException` → 500/409
- ห้ามเรียก `DbContext` ตรง ๆ — ใช้ port (`I…Store`) ใน slice นั้น
- 1 handler = 1 transaction (save ครั้งเดียวตอนท้าย) เว้นแต่มีเหตุผลชัดเจน

## 4. Endpoint — `<UseCase>Endpoint.Server.cs`

```csharp
public sealed class CreateVenueEndpoint : IEndpoint
{
  public void Map(IEndpointRouteBuilder app) =>
    app.MapPost(CreateVenue.Route.Pattern,
        async (CreateVenue.Command command, ISender sender, CancellationToken ct) =>
          (await sender.Send(command, ct)).ToHttpResult())
      .WithName(CreateVenue.Route.Name)
      .WithTags("Venues")
      .RequireAuthorization();
}
```

กฎ:
- ตัว endpoint ทำแค่ bind → send → map result; ห้ามมี business logic
- `AllowAnonymous()` เฉพาะ endpoint ที่เปิดสาธารณะจริง
- endpoint ถูก discovery อัตโนมัติ (`MapEndpoints()` scan `IEndpoint`) — ไม่ต้องแก้ `Program.cs`

## 5. ถ้ามี persistence ใหม่

1. สร้าง/แก้ aggregate ใน `<Slice>.Domain.cs` (แก้ที่ slice root ไม่ใช่ในโฟลเดอร์ use case)
2. เพิ่ม `DbSet` + configuration ใน `<Aggregate>Configuration.Infrastructure.cs`
3. เพิ่ม port ใน `<Aggregate>Store.Application.cs` + implementation ใน `<Aggregate>Store.Infrastructure.cs`
4. ลงทะเบียนใน `src/server/projects/Cozy.Infrastructure/DependencyInjection.cs`

## 6. Tests

| ระดับ | ที่วาง | ต้องมีเมื่อ |
|-------|--------|------------|
| Domain rules | `tests/Cozy.Server.UnitTests` | มี invariant ใหม่ (ราคา, สถานะ, เวลา) |
| Validator | `tests/Cozy.Server.UnitTests` | มีกฎ input ใหม่ |
| Contract serialization | `tests/Cozy.Server.UnitTests` | มี shape ใหม่ที่ mobile ใช้ |
| Slice flow (DB) | ยังไม่มีใน repo — เพิ่ม `tests/Cozy.Server.IntegrationTests` เมื่อมี Postgres ใน CI | ก่อน shipping |

## Definition of done

- [ ] `dotnet build Cozy.sln` — 0 warning (warning = error)
- [ ] test ใหม่ผ่าน (`dotnet test`)
- [ ] `FeatureFileNameTests` ผ่าน (ชื่อไฟล์ลงท้ายด้วย layer ที่ถูก)
- [ ] route อยู่ใน `api/v1/...` และมี `.WithName(...)`
- [ ] ถ้าแตะ schema: เปิด `compose.yaml` → `dotnet ef migrations add <Name>` (ก่อนขึ้น environment ร่วม)
- [ ] อัปเดต `docs/00-architecture-overview.md` §12 ถ้าเพิ่ม slice ใหม่
