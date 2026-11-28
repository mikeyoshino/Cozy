> The customer Feed, Radar, booking screens and startup animation now use native MAUI. The Android emulator run covers the flows listed in the [device verification record](features/mobile-native-migration/DEVICE-VERIFICATION.md). iOS and real Stripe settlement still require verification. See the [native architecture](features/mobile-native-migration/ARCHITECTURE.md).


# Mobile

แท็บ Radar แสดงร้านจากพิกัดที่ลงทะเบียนไว้ใน Club App ทดสอบบน Android Emulator ด้วย GPS จำลองที่ทองหล่อและแผนที่สำรองแล้ว ทั้งการปรับรัศมี เปิดรายการร้าน และดูรายละเอียดร้าน หากต้องการแผนที่ถนนของ Google ให้ตั้งค่าตามหัวข้อ Google Maps key

Feed and Profile use the real API client. Profile now supports saved music
preferences and private date-only birth dates through native completion/editing.
Community has native Chat/Friends/Party tabs, profile sheets, Party creation and
host approval, full-screen sky-blue chat and private photo uploads. Marketplace
remains outside this feature.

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
if (!result.Success) { Error = result.UserMessage; }   // result.Code = 1400 ฯลฯ
else foreach (var post in result.Data!.Posts) { ... }
```

- `BearerTokenHandler` แนบ token จาก `IAuthStore` ทุก request และล้าง token เมื่อได้ 401
- `SecureAuthStore` เก็บ token ใน `SecureStorage` (มี `InMemoryAuthStore` สำหรับ test)
- DI: `builder.Services.AddCozyMobile(o => o.BaseUrl = "http://10.0.2.2:5080");`

### Native profile completion and editing

`IProfilesApi` is a focused port implemented by the same `CozyApi`, HTTP
configuration, bearer handler and response-envelope transport as `ICozyApi`.
It calls own-profile GET/PUT, discovery and public-profile routes.

After real email/phone authentication or session restoration, incomplete profile
flags open the native profile editor. Completion requires the remaining birth
date and genre choices; a successful PUT that still reports incomplete does not
advance into the application. Ordinary editing preserves the nullable birth-date
contract. Age 20 is a Party admission policy, not a signup restriction.

The editor loads actual genre IDs, preserves edits on a version conflict, and
requires explicit reload before retrying a stale save. Loading failures keep the
valid session and expose retry. Account/token changes cancel obsolete work and
clear private profile state.

The native date picker keeps a Gregorian date-only value for JSON/PostgreSQL;
Thai Buddhist-year display does not convert the stored date through UTC. Public
profiles expose self-declared age, not the full birth date. Public photo
publication/private chat images remain separate feature boundaries.

### Social session, drafts and notifications

One `SocialSession` belongs to the authenticated application root, not rows or
threads. Account changes/logout cancel transport and private page work. Reconnect
uses authoritative forward history; read cursors are posted only for persisted
messages actually displayed in the foreground. Draft client IDs and private upload
bytes are stored before HTTP in an account-bound AES-GCM journal with a platform
secure key. Failed/uncertain sends remain available for explicit retry.

User Android now requires API 23+ because the Firebase Messaging 25 binding
requires Android 6+. `Xamarin.Firebase.Messaging` is pinned to 125.0.0 to retain
compatibility with the existing Google Maps/AndroidX graph. Supply Firebase app
configuration externally with `COZY_FIREBASE_CONFIG`; do not commit it or service
account keys. Request notification permission on Android 13+ in device settings.
APNs needs an entitled/signed iOS application and external server credentials.
`Platforms\iOS\Entitlements.plist` is connected through `CodesignEntitlements`;
set the configured APNs environment/signing values for the intended deployment.
`GET /api/v1/push/capability` reports unconfigured providers explicitly. An AOSP
emulator without GMS cannot qualify real FCM delivery.

Settings in Profile open explicit public photo publication or notification status.
Initial introductions and accepting replies remain text-only. Chat content is
downloaded with bearer authorization into bounded account/page-scoped memory,
never a public URI image source.

Device removal sends the installation proof and a persisted newer revision.
An uncertain removal retries the same revision; an intentional new registration
advances beyond it. A failed cleanup remains visible and does not silently clear
the current authentication session. Party creation likewise persists an
account-scoped `ClientCreationId` before HTTP and reuses it for uncertain retries.

Owner-only public-photo processing retry is available at
`POST /api/v1/profiles/me/photos/{id}/retry` with `expectedVersion`.
It cannot retry Feed or private-chat media under the public-profile purpose.

## ฟอนต์

UI ทั้งแอปใช้ **Google Sans** (`Google Sans Flex`, SIL OFL 1.1) — สร้าง static weight Regular/Medium/Bold
จาก variable font ใน [google/fonts/ofl/googlesansflex](https://github.com/google/fonts/tree/main/ofl/googlesansflex)
แล้ว register ใน `MauiProgram.ConfigureFonts` (`GoogleSans` / `GoogleSansMedium` / `GoogleSansBold`) และตั้งเป็นค่าเริ่มต้นใน `Resources/Styles/CozyStyles.xaml`
Google Sans ไม่มี glyph ไทย (เจตนา) ข้อความไทยจึงใช้ Android system fallback (Noto Sans Thai) โดยอัตโนมัติ — ตรวจบน emulator แล้วอ่านได้ปกติ

## หน้าที่ผูกข้อมูลแล้ว

| หน้า | เรียกใช้อะไร | หมายเหตุ |
|---|---|---|
| `Features/Feed/FeedPage` | `GetFeedQuery` | RefreshView + CollectionView |
| `Features/Radar/RadarPage` | `GetGenresQuery`, `SearchRadarQuery`, `GetVenueScheduleQuery` | หมุดและรายการร้านตามพิกัดที่ร้านลงทะเบียน เรียงตามระยะทาง แตะร้านเพื่อดูตารางแสดงและข้อเสนอ |
| `Features/Profile/ProfilePage` | `GetMeQuery`, `GetOwnProfileQuery`, `GetGenresQuery` | Real bio/preferences, edit action and existing session/logout behavior |
| `Features/Profile/ProfileEditorPage` | `GetOwnProfileQuery`, `GetGenresQuery`, `UpdateOwnProfileCommand` | Native signup completion/editing, private birth date, version conflict/reload |
| `Features/Community/CommunityPage` | Conversation lists, profile discovery and Party lists | Native Chat/Friends/Party tabs and existing app navigation |
| `Features/Community/ConversationPage` | Messages, private attachments and read cursors | Dark incoming bubbles and sky-blue outgoing bubbles; durable retries and HTTP catch-up |
| `Features/Community/FriendProfileSheet` | Public profile and explicitly published photos | Shared genres, self-declared age and public gallery; private DOB/chat photos remain excluded |
| `Features/Community/CreatePartyPage`, `PartyDetailPage` | Party creation, membership requests and host approval | Capacity includes host; no product maximum; pending requests cannot enter chat |

Community now has native Social screens. Their final device/reliability acceptance
and production capacity qualification are separate from implementation.
Marketplace remains outside this Social change.

## Base URL

| สภาพแวดล้อม | ค่า |
|---|---|
| Android emulator | `http://10.0.2.2:5080` (ค่าเริ่มต้น) |
| เครื่องจริงในวง LAN เดียวกัน | `http://<ip ของเครื่อง dev>:5080` |

`AndroidManifest.xml` เปิด `usesCleartextTraffic` ไว้สำหรับ dev (HTTP) — ก่อนขึ้น production ต้องเปลี่ยนเป็น HTTPS และปิด flag นี้

## Google Maps key

หน้า Radar ใช้แผนที่สำรองแสดงตำแหน่งผู้ใช้ วงรัศมี และหมุดจาก API ได้เมื่อใช้ placeholder หากต้องการแผนที่ถนนของ Google ให้กำหนด Maps SDK key สำหรับแอป

- **Android:** วาง API key หนึ่งบรรทัดใน `src/mobile/Cozy.User.App/.env.android-maps` (Git ignore) หรือกำหนด environment variable `COZY_ANDROID_MAPS_API_KEY` ก่อน build แล้วติดตั้งแอปใหม่ ตัวแปร environment มีลำดับสูงกว่าไฟล์ในเครื่อง
- **iOS:** ส่ง key เป็น argument ของ `UseMPowerKitGoogleMaps(...)` ใน `src/mobile/Cozy.User.App/MauiProgram.cs`
  ภายใน `#if IOS` (Android ไม่ใช้ค่านี้)
- **Billing:** ต้องเปิด billing ใน Google Cloud project และเปิด Maps SDK for Android (และ Maps SDK for iOS ถ้าทำ iOS) ก่อน key ถึงจะใช้ได้
- ห้าม commit key จริง — ใช้ placeholder ใน repo แล้วใส่ key เฉพาะเครื่อง/CI secret

## ทดสอบร้านในรัศมีบน Android emulator

1. รัน Customer API ในโหมด Development ตามคำสั่งด้านล่าง เพื่อสร้างข้อมูลตัวอย่างใน PostgreSQL ฐานเดียวกับที่ Club API ใช้ลงทะเบียนร้าน
2. ตั้งตำแหน่ง emulator เป็นทองหล่อด้วย `adb emu geo fix 100.5820 13.7400` (ลองจิจูดก่อนละติจูด) เปิดแท็บเรดาร์และอนุญาตตำแหน่ง หากปฏิเสธสิทธิ์ แอปจะระบุว่าใช้ตำแหน่งตัวอย่างทองหล่อ
3. เลือกแนวเพลงทั้งหมด ที่รัศมี 1 กม. จะพบ **Soi Corner Café** ห่างประมาณ 0.2 กม. ขยายเป็น 5 กม. แล้วจะพบ **Phrom Phong Terrace** ห่างประมาณ 1.8 กม. ทั้งสองร้านมาจาก server seed และไม่มีรอบแสดง
4. แตะหมุดหรือชื่อร้านเพื่อตรวจรายละเอียด ร้านที่ลงทะเบียนผ่าน Club App และเปิดใช้งานจะแสดงตามพิกัดจริงเมื่ออยู่ภายในวงรัศมี

## ทดสอบการอัปเดตสดและจองตั๋วใบสุดท้าย

1. เปิดรายละเอียดร้านบน Android แล้วแก้เวลาการแสดงจาก Club App ที่ใช้ฐานข้อมูลเดียวกัน เมื่อบันทึกแล้วให้สังเกตเวลาในแถวเดิมและตำแหน่งที่เลื่อนอ่านอยู่
2. เปิดหน้าจองของร้านเดียวกันด้วยบัญชีลูกค้าสองบัญชี เลือกตั๋วที่เหลือหนึ่งใบ เมื่อบัญชีแรกกดจอง ยอดที่อีกบัญชีเห็นจะลดลง หากกดพร้อมกัน API จะให้สิทธิ์เพียงบัญชีเดียว
3. การจองจะกันตั๋วหรือโต๊ะไว้สูงสุด 10 นาที ตรวจเวลาหมดอายุจากรายการจอง เมื่อหมดเวลาโดยยังไม่ได้ชำระ สิทธิ์จะกลับมาให้จองได้ ใน Development ระบบใช้ผู้ให้บริการชำระเงินจำลอง
4. หากเน็ตหลุดขณะกดจอง ให้เปิดร้านเดิมด้วยบัญชีเดิมแล้วลองคำขอเดิมอีกครั้ง แอปเก็บจำนวนและรหัสคำขอไว้บนเครื่องจนได้รับผลยืนยัน เมื่อชำระสำเร็จแล้วจะดูรหัสเข้าชมแต่ละใบได้ในรายการจอง

Customer API รับเหตุการณ์หลัง PostgreSQL ยืนยันธุรกรรม แล้วแจ้งมือถือผ่าน SignalR ที่ `/hubs/venues` แอปโหลดข้อมูลจาก HTTP เมื่อเปิดหน้าและหลังเชื่อมต่อใหม่ ในระบบที่ติดตั้งแยกเครื่องให้ใช้ฐานข้อมูลเดียวกันสำหรับ Club API และ Customer API และเปิดเส้นทาง Hub ผ่าน reverse proxy ด้วย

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

For native profile acceptance, use an owned device/AVD and an isolated API,
not another developer's application or database. Build with
`-p:ApplicationId=com.cozy.user.socialtest` and the isolated `CozyApiBaseUrl`.
Select the device with `ANDROID_SERIAL`, set `ADB` to the installed SDK's
platform-tools executable, and set `COZY_NATIVE_PACKAGE` to that isolated ID.
From a signed-out state, run:

```powershell
python tests\visual\native_mobile.py --flow profile-preferences
```

The flow covers real email signup, null-birth-date completion blocking, genre
selection, saved profile restoration and native editing. Use a separate
`COZY_NATIVE_OUTPUT` directory for evidence. Do not clear app data to make
restoration pass, replace `com.cozy.user`, or describe development OTP tests as
real SMS/FCM delivery. The Android build requires the pinned SDK, the
`maui-android` workload and a compatible JDK 21.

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
