# Adding a feature

> โครงสร้าง v0.4: **5 projects** — `Cozy.Api` (controllers), `Cozy.Application` (handlers + abstractions),
> `Cozy.Domain` (entities), `Cozy.Infrastructure` (EF Core + repositories), `Cozy.Contracts` (request/response/
> validator/route/error code ที่ mobile อ้างได้)

---

## 0. ก่อนเริ่ม

| อยากเพิ่ม | ไปที่ |
|---|---|
| command/query + response + validator + route | `Cozy.Contracts/Features/<Slice>/<UseCase>/` |
| handler | `Cozy.Application/Features/<Slice>/<UseCase>/` |
| entity / invariant | `Cozy.Domain/Features/<Slice>/` |
| ตาราง / EF mapping | `Cozy.Infrastructure/Features/<Slice>/` |
| HTTP route | `Cozy.Api/Features/<Slice>/<Slice>Controller.cs` |

ตั้งชื่อ use case เป็นกริยา + คำนาม (`create-trip`, `get-venue`) และแยกเป็น `Command` (เขียน) หรือ `Query` (อ่าน)

## 1. Domain — `Cozy.Domain/<Slice>/<Entity>.cs`

```csharp
namespace Cozy.Domain.Trips;

public readonly record struct TripId(Guid Value);

public sealed class Trip : AggregateRoot<TripId>
{
  private Trip() : base(default) => Destination = null!;

  private Trip(TripId id, string destination) : base(id) => Destination = destination;

  public string Destination { get; private set; }

  public static Trip Create(string destination) =>
    new(new TripId(Guid.NewGuid()), Guard.NotEmpty(destination, nameof(destination)));

  public void ChangeDestination(string destination) =>
    Destination = Guard.NotEmpty(destination, nameof(destination));
}
```

- `Cozy.Domain` ไม่มี dependency ใด ๆ (ห้าม EF/ASP.NET) — มี test บังคับ
- invariant อยู่ใน constructor / named method ไม่มี public setter

## 2. Contracts — `Cozy.Contracts/Features/<Slice>/<UseCase>/<UseCase>Command.cs`

```csharp
namespace Cozy.Contracts.Trips.CreateTrip;

public sealed record CreateTripCommand(string Destination) : IRequest<Result<CreateTripResponse>>
{
  public const string RouteTemplate = "api/v1/trips";
  public const string RouteName = "trips.create";

  public string Path => RouteTemplate;
}

public sealed record CreateTripResponse(Guid TripId);

public sealed class CreateTripValidator : AbstractValidator<CreateTripCommand>
{
  public CreateTripValidator() => RuleFor(command => command.Destination).NotEmpty().MaximumLength(200);
}
```

`Cozy.Contracts` ห้ามอ้าง EF/ASP.NET/Domain — มี test บังคับ (mobile อ้าง project นี้)

## 3. Handler — `Cozy.Application/Features/Trips/CreateTrip/CreateTripHandler.cs`

```csharp
public sealed class CreateTripHandler(IRepository<Trip> trips, IUnitOfWork unitOfWork)
  : IRequestHandler<CreateTripCommand, Result<CreateTripResponse>>
{
  public async Task<Result<CreateTripResponse>> Handle(CreateTripCommand command, CancellationToken cancellationToken)
  {
    var trip = Trip.Create(command.Destination);
    db.Trips.Add(trip);
    await db.SaveChangesAsync(cancellationToken);
    return new CreateTripResponse(trip.Id.Value);
  }
}
```

- handler ใช้ `IRepository<T>` ตัวเดียวทุก aggregate + `IUnitOfWork` สำหรับ save
- query ที่ซับซ้อนให้ compose จาก `IRepository<T>.Query()` (ดู `SearchRadarHandler` เป็นตัวอย่าง)
- Service ที่ใช้หลาย aggregate ดึง repository จาก `unitOfWork.Repository<TEntity>()` และบันทึกผ่าน `unitOfWork.SaveChangesAsync(ct)` เพื่อให้รายการหลักและ audit ใช้ context เดียวกัน
- งานที่ต้องล็อกก่อนอ่าน เช่น เผยแพร่ตารางหรือจองตั๋ว ให้เริ่มด้วย `ExecuteInTransactionAsync` แล้วอ่าน แก้ และบันทึกภายใน callback ส่วน SQL เฉพาะ PostgreSQL อยู่ใน `Cozy.Infrastructure/Persistence`
- handler ห้ามใช้ `HttpContext`/`IResult` (มี test บังคับ) เพื่อให้เรียกจาก background job ได้
- validator ทำได้แค่กฎของข้อมูล (ห้ามแตะ DB)

## 3. Infrastructure — `Cozy.Infrastructure/Persistence/`

- mapping: `Configurations/TripConfiguration.cs`
- repository: `Repositories/TripRepository.cs`
- `CozyDbContext` เพิ่ม `DbSet<Trip>`
- เพิ่ม `DbSet<Trip>` ใน `IAppDbContext` (Application) และ `CozyDbContext` (Infrastructure)

## 4. Api — `Cozy.Api/Controllers/TripsController.cs`

```csharp
[ApiController]
public sealed class TripsController(ISender sender) : ApiControllerBase
{
  [HttpPost(CreateTripCommand.RouteTemplate)]
  [Authorize]
  public async Task<IActionResult> Create(
    [FromBody] CreateTripCommand command,
    CancellationToken cancellationToken) =>
    ToActionResult(await sender.Send(command, cancellationToken));
}
```

`ToActionResult` แปลง `Result<T>` เป็น envelope ให้เอง

## 5. Error code ของ slice

`Cozy.Application/<Slice>/<Slice>ErrorCode.cs`:

```csharp
public enum TripsErrorCode
{
  [ApiError(404, "Trip not found.")] TripNotFound = 1700
}
```

ข้อความ validation และ error ใน API ใช้ภาษาอังกฤษ สำหรับ Club Web ให้เรียกข้อความ UI ผ่าน `IStringLocalizer<SharedResource>` และเพิ่ม key เดียวกันใน `Resources/SharedResource.resx` (อังกฤษ) และ `Resources/SharedResource.th.resx` (ไทย) รวมถึง label, aria-label และข้อความแจ้งผล ทดสอบหน้าเดิมด้วย `?culture=th-TH` และ `?culture=en-US` สำหรับแอปมือถือ คำแปล error เดิมอยู่ใน `src/shared/Presentation/ThaiApiMessages.cs`

handler คืน `ApiError.From(TripsErrorCode.TripNotFound)` (implicit conversion เป็น `Result<T>`)
กฎที่ domain throw (`DomainException`) → map เป็น code ที่ `Cozy.Api/Errors/DomainErrors.cs`

## 6. Response envelope (ทุก endpoint เหมือนกัน)

```json
{ "success": true, "data": { } }
{ "success": false, "code": 1100, "message": "The requested venue was not found.", "data": null }
```

- สำเร็จ → ไม่มี `code`
- validation → `code: 100` + `errors: { field: [messages] }`
- 401 → `101`, 403 → `102`, 500 → `500`

## Definition of done

- [ ] Evaluate observability before coding and complete the [observability checklist](observability/instrumentation-guide.md). Reuse existing signals when sufficient.
- [ ] `dotnet build Cozy.sln` — 0 warning
- [ ] tests ผ่าน (unit + architecture)
- [ ] `StructureTests` ผ่าน (handler มี command/query, controller ลงทะเบียน route, controller ไม่แตะ DbContext)
- [ ] route อยู่ใน `api/v1/...`
- [ ] ถ้าแตะ schema: `dotnet ef migrations add <Name>`
