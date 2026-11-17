# Mobile

สถานะ: โครง + API client ใช้งานได้จริง — 3 แท็บฝั่งผู้ใช้ดึงข้อมูลจาก API แล้ว (Feed, Radar, Profile)
อีก 2 แท็บ (Community, Marketplace) ยังเป็นหน้าเปล่าเพราะฝั่ง server ยังไม่มี endpoint ให้อ่าน

## Projects

```
src/mobile/
├── Cozy.Mobile.Core/      net10.0 — API client, auth contract, MVVM base (unit-testable, ไม่มี MAUI)
├── Cozy.Mobile.Shared/    MAUI lib — SecureStorage, DI (AddCozyMobile), ServiceHelper
├── Cozy.User.App/         ผู้ใช้ 5 แท็บ: Feed · Radar · Community · Marketplace · Profile
└── Cozy.Store.App/        ร้าน 5 แท็บ: Dashboard · Schedule · Scan · Posts · Venue
```

## API client

`ICozyApi` มีเมธอดต่อ use case ฝั่ง server 1 ตัว (13 ตัว) ใช้ `Path` จาก contract เป็น route
และแกะ envelope `{ success, code, data }` เป็น `ApiResult<T>` ให้อัตโนมัติ

```csharp
var result = await api.GetFeedAsync(new GetFeedQuery());
if (!result.Success) { Error = result.Message; }   // result.Code = 1400 ฯลฯ
else foreach (var post in result.Data!.Posts) { ... }
```

- `BearerTokenHandler` แนบ token จาก `IAuthStore` ทุก request และล้าง token เมื่อได้ 401
- `SecureAuthStore` เก็บ token ใน `SecureStorage` (มี `InMemoryAuthStore` สำหรับ test)
- DI: `builder.Services.AddCozyMobile(o => o.BaseUrl = "http://10.0.2.2:5080");`

## หน้าที่ผูกข้อมูลแล้ว

| หน้า | เรียกใช้อะไร | หมายเหตุ |
|---|---|---|
| `Features/Feed/FeedPage` | `GetFeedQuery` | RefreshView + CollectionView |
| `Features/Radar/RadarPage` | `SearchRadarQuery` | ใช้พิกัดกรุงเทพฯ กลางเมืองก่อน (ยังไม่ต่อ GPS) |
| `Features/Profile/ProfilePage` | `GetMeQuery`, `VerifyOtpCommand` | กรอกเบอร์ → กดเข้าสู่ระบบ (OTP ตอนนี้รับ `123456`) |

`Community` / `Marketplace` เป็น `ContentPage` เปล่า — รอ endpoint ฝั่ง server

## Base URL

| สภาพแวดล้อม | ค่า |
|---|---|
| Android emulator | `http://10.0.2.2:5080` (ค่าเริ่มต้น) |
| เครื่องจริงในวง LAN เดียวกัน | `http://<ip ของเครื่อง dev>:5080` |

`AndroidManifest.xml` เปิด `usesCleartextTraffic` ไว้สำหรับ dev (HTTP) — ก่อนขึ้น production ต้องเปลี่ยนเป็น HTTPS และปิด flag นี้

## Build / run

```powershell
docker compose up -d postgres
dotnet run --project src/server/Cozy.Api          # http://localhost:5080

dotnet build src/mobile/Cozy.User.App/Cozy.User.App.csproj -f net10.0-android
dotnet build src/mobile/Cozy.User.App/Cozy.User.App.csproj -f net10.0-android -t:Run
```

## Tests

```powershell
# unit tests ของ client (ใช้ fake HttpMessageHandler ไม่ต้องมี API)
tests\Cozy.Mobile.Tests\bin\Debug\net10.0\Cozy.Mobile.Tests.exe

# live round-trip กับ API จริง
$env:COZY_API_URL='http://localhost:5080'
tests\Cozy.Mobile.Tests\bin\Debug\net10.0\Cozy.Mobile.Tests.exe
```

## TFM

| OS ที่ build | TFM |
|---|---|
| Windows | `net10.0-android` |
| macOS | + `net10.0-ios`, `net10.0-maccatalyst` |

`net10.0-windows` ยังไม่เปิด เพราะ `MakePri.exe` ถูกบล็อกสิทธิ์ในเครื่องนี้ — เพิ่มกลับได้ด้วยบรรทัดใน csproj:

```xml
<TargetFrameworks Condition="$([MSBuild]::IsOSPlatform('windows'))">$(TargetFrameworks);net10.0-windows10.0.19041.0</TargetFrameworks>
```

mobile projects ปิด Central Package Management เพราะ template ของ MAUI กำหนด version เองผ่าน `$(MauiVersion)`
