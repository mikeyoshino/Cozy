# Mobile

สถานะ: Radar implemented (compile-verified) — แท็บ Radar มีแผนที่ Google + GPS + ตัวกรอง + sheet/detail ครบแล้ว
และ compile ผ่านทั้ง solution แต่ยังไม่ได้รันบน emulator เพราะเครื่องนี้ยังไม่มี Google Maps API key (ดูหัวข้อ Google Maps key)
ส่วน Feed/Profile ใช้งานได้จริงด้วย API client — Community/Marketplace ยังเป็นหน้าเปล่าเพราะฝั่ง server ยังไม่มี endpoint ให้อ่าน

## Projects

```
src/mobile/
├── Cozy.Mobile.Core/      net10.0 — API client, auth contract, MVVM base, radar ViewModel + location/map abstractions (unit-testable, ไม่มี MAUI)
├── Cozy.Mobile.Shared/    MAUI lib — SecureStorage, DI (AddCozyMobile), ServiceHelper, MauiLocationProvider
├── Cozy.User.App/         ผู้ใช้ 5 แท็บ: Feed · Radar · Community · Marketplace · Profile
└── Cozy.Store.App/        ร้าน 5 แท็บ: Dashboard · Schedule · Scan · Posts · Venue
```

## API client

`ICozyApi` มีเมธอดต่อ use case ฝั่ง server 1 ตัว (14 ตัว) ใช้ `Path` จาก contract เป็น route
และแกะ envelope `{ success, code, data }` เป็น `ApiResult<T>` ให้อัตโนมัติ

```csharp
var result = await api.GetFeedAsync(new GetFeedQuery());
if (!result.Success) { Error = result.Message; }   // result.Code = 1400 ฯลฯ
else foreach (var post in result.Data!.Posts) { ... }
```

- `BearerTokenHandler` แนบ token จาก `IAuthStore` ทุก request และล้าง token เมื่อได้ 401
- `SecureAuthStore` เก็บ token ใน `SecureStorage` (มี `InMemoryAuthStore` สำหรับ test)
- DI: `builder.Services.AddCozyMobile(o => o.BaseUrl = "http://10.0.2.2:5080");`

## ฟอนต์

UI ทั้งแอปใช้ **Google Sans** (`Google Sans Flex`, SIL OFL 1.1) — สร้าง static weight Regular/Medium/Bold
จาก variable font ใน [google/fonts/ofl/googlesansflex](https://github.com/google/fonts/tree/main/ofl/googlesansflex)
แล้ว register ใน `MauiProgram.ConfigureFonts` (`GoogleSans` / `GoogleSansMedium` / `GoogleSansBold`) และตั้งเป็นค่าเริ่มต้นใน `Resources/Styles/CozyStyles.xaml`
Google Sans ไม่มี glyph ไทย (เจตนา) ข้อความไทยจึงใช้ Android system fallback (Noto Sans Thai) โดยอัตโนมัติ — ตรวจบน emulator แล้วอ่านได้ปกติ

## หน้าที่ผูกข้อมูลแล้ว

| หน้า | เรียกใช้อะไร | หมายเหตุ |
|---|---|---|
| `Features/Feed/FeedPage` | `GetFeedQuery` | RefreshView + CollectionView |
| `Features/Radar/RadarPage` | `GetGenresQuery`, `SearchRadarQuery` | แผนที่ Google (MPowerKit) + pin ศิลปิน + วงรัศมี; center จาก GPS หรือทองหล่อเมื่อไม่ได้สิทธิ์ |
| `Features/Profile/ProfilePage` | `GetMeQuery`, `VerifyOtpCommand` | กรอกเบอร์ → กดเข้าสู่ระบบ (OTP ตอนนี้รับ `123456`) |

`Community` / `Marketplace` เป็น `ContentPage` เปล่า — รอ endpoint ฝั่ง server

## Base URL

| สภาพแวดล้อม | ค่า |
|---|---|
| Android emulator | `http://10.0.2.2:5080` (ค่าเริ่มต้น) |
| เครื่องจริงในวง LAN เดียวกัน | `http://<ip ของเครื่อง dev>:5080` |

`AndroidManifest.xml` เปิด `usesCleartextTraffic` ไว้สำหรับ dev (HTTP) — ก่อนขึ้น production ต้องเปลี่ยนเป็น HTTPS และปิด flag นี้

## Google Maps key

ซอร์สในเครื่องนี้ยังใช้ placeholder `REPLACE_WITH_GOOGLE_MAPS_API_KEY` — ยังไม่มี key จริง จึงยังไม่เคยรันแผนที่บน emulator
ถ้าไม่มี/ไม่ถูกต้อง key แผนที่จะไม่ขึ้น (เจอช่องว่างหรือเทา) แต่หน้า Radar ยังแสดงลิสต์ได้

- **Android:** แทน `REPLACE_WITH_GOOGLE_MAPS_API_KEY` ใน `src/mobile/Cozy.User.App/Platforms/Android/AndroidManifest.xml`
  (`com.google.android.geo.API_KEY`) — Android build อ่าน key จาก manifest เท่านั้น
- **iOS:** ส่ง key เป็น argument ของ `UseMPowerKitGoogleMaps(...)` ใน `src/mobile/Cozy.User.App/MauiProgram.cs`
  ภายใน `#if IOS` (Android ไม่ใช้ค่านี้)
- **Billing:** ต้องเปิด billing ใน Google Cloud project และเปิด Maps SDK for Android (และ Maps SDK for iOS ถ้าทำ iOS) ก่อน key ถึงจะใช้ได้
- ห้าม commit key จริง — ใช้ placeholder ใน repo แล้วใส่ key เฉพาะเครื่อง/CI secret

## ทดสอบบน emulator (ยัง unverified)

checklist นี้ยังไม่ได้รัน เพราะไม่มี Google Maps key — ต้องใช้ system image ที่มี Google Play services/Google APIs (ไม่ใช่ AOSP image)

- [ ] ใส่ key แล้วเปิดแอป: แผนที่ Google ขึ้นจริง (ไม่ใช่ช่องว่าง/เทา) — ยืนยัน key + billing
- [ ] ตั้ง location ของ emulator (Extended controls → Location → เช่น `13.7400, 100.5820`) แล้วเปิดแท็บ Radar: center = ตำแหน่งเครื่อง, ป้าย "ตำแหน่งของคุณ"
- [ ] กด "ตำแหน่งฉัน" แล้ว **อนุญาต** permission: center ขยับตาม GPS ปัจจุบัน
- [ ] **ปฏิเสธ** permission: center = ทองหล่อ + ป้าย "ตำแหน่งตัวอย่าง · ทองหล่อ" (fallback)
- [ ] pin รูปศิลปินขึ้นครบตามข้อมูล seed + วงรัศมีตามสไลเดอร์
- [ ] แตะ pin → pin ถูก highlight และ sheet เลื่อนไปอีเวนต์นั้น
- [ ] แตะรายการใน sheet → detail แสดงอีเวนต์ + ตารางงานถัดไปของร้าน (`GetVenueSchedule`)
- [ ] แตะ chip genre → โหลดใหม่ด้วย `genreIds` ที่เลือก; แตะ "ทั้งหมด" → เคลียร์ตัวกรอง
- [ ] ลากสไลเดอร์รัศมี → debounce 400ms แล้วยิง API ครั้งเดียว (ไม่ยิงรัว)
- [ ] ปิด API แล้วเปิดหน้า → error banner + ปุ่ม "ลองใหม่"; ตั้ง location ไกลจนไม่มีอีเวนต์ → empty state
- [ ] หมุน/สลับ tab แล้วกลับมา → แผนที่ยังแสดง center/radius/pins เดิม (ViewModel เป็น singleton)

## Build / run

```powershell
docker compose up -d postgres

# ไม่มี launchSettings.json — ต้องตั้ง URL เอง และต้องเป็น Development เพื่อให้ EF migration + seed ทำงาน
$env:ASPNETCORE_ENVIRONMENT='Development'
$env:ASPNETCORE_URLS='http://localhost:5080'
dotnet run --project src/server/Cozy.Api

dotnet build src/mobile/Cozy.User.App/Cozy.User.App.csproj -f net10.0-android
dotnet build src/mobile/Cozy.User.App/Cozy.User.App.csproj -f net10.0-android -t:Run
```

ถ้าไม่ตั้ง `ASPNETCORE_URLS` API จะฟัง default port (5000) ไม่ใช่ 5080 ที่แอปชี้อยู่;
ถ้าไม่ตั้ง `ASPNETCORE_ENVIRONMENT=Development` จะไม่ apply migration/seed และไม่มี OpenAPI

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

**หมายเหตุ maccatalyst:** `MPowerKit.GoogleMaps` 4.0.0 ไม่มี asset สำหรับ `net10.0-maccatalyst` — restore/build บน macOS สำหรับ TFM นี้จะล้มเหลว
(Android/iOS ใช้ได้) ถ้าต้องรัน maccatalyst ให้เอา TFM นี้ออกจาก csproj หรือเปลี่ยน package

`net10.0-windows` ยังไม่เปิด เพราะ `MakePri.exe` ถูกบล็อกสิทธิ์ในเครื่องนี้ — เพิ่มกลับได้ด้วยบรรทัดใน csproj:

```xml
<TargetFrameworks Condition="$([MSBuild]::IsOSPlatform('windows'))">$(TargetFrameworks);net10.0-windows10.0.19041.0</TargetFrameworks>
```

mobile projects ปิด Central Package Management เพราะ template ของ MAUI กำหนด version เองผ่าน `$(MauiVersion)`
