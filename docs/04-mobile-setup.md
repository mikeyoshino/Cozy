# Mobile setup

สถานะ: **scaffold เท่านั้น** — ยังไม่มี business logic หรือ API client (ตามที่ตกลงว่าจะ implement ทีหลัง)

## Projects

```
src/mobile/
├── Cozy.Mobile.Shared/    MAUI class library — จะเก็บ API client, auth, design system, MVVM base
├── Cozy.User.App/         แอปผู้ใช้  5 แท็บ: Feed · Radar · Community · Marketplace · Profile
└── Cozy.Store.App/        แอปร้าน    5 แท็บ: Dashboard · Schedule · Scan · Posts · Venue
```

- ทุกแท็บเป็น `ContentPage` เปล่า ๆ (`Features/<Slice>/<Slice>Page.xaml`) ยังไม่มี UI/logic
- `AppShell.xaml` เป็น `TabBar` ที่ผูก route ต่อแท็บ (`feed`, `radar`, …)
- `Cozy.Mobile.Shared` อ้าง `Cozy.Contracts` แล้ว → แอปสามารถใช้ `GetVenueQuery.Path` และ `ApiResponse<T>` ได้ทันที

## Target frameworks

| OS ที่ build | TFM |
|---|---|
| Windows (ตอนนี้) | `net10.0-android` |
| macOS | + `net10.0-ios`, `net10.0-maccatalyst` |

`net10.0-windows` ถูกถอดออกชั่วคราว เพราะ `MakePri.exe` ถูกบล็อกสิทธิ์ในเครื่องนี้ (`0x80070005`)
ถ้าต้องการรันบน Windows desktop ให้เพิ่มบรรทัดนี้กลับใน csproj ทั้งสามตัว:

```xml
<TargetFrameworks Condition="$([MSBuild]::IsOSPlatform('windows'))">$(TargetFrameworks);net10.0-windows10.0.19041.0</TargetFrameworks>
```

## Build / run

```powershell
# build ทุกอย่าง (server + tests + mobile android)
dotnet build Cozy.sln

# build เฉพาะแอปผู้ใช้
dotnet build src/mobile/Cozy.User.App/Cozy.User.App.csproj -f net10.0-android

# ติดตั้งลง emulator/เครื่องจริง (ต้องมี AVD หรือ USB device)
dotnet build src/mobile/Cozy.User.App/Cozy.User.App.csproj -f net10.0-android -t:Run
```

## หมายเหตุ

- โปรเจกต์ mobile ปิด Central Package Management (`ManagePackageVersionsCentrally=false`)
  เพราะ template ของ MAUI กำหนด version เองผ่าน `$(MauiVersion)`
- ยังไม่มี test project ของ mobile — จะเพิ่ม `Cozy.Mobile.Tests` เมื่อเริ่มมี logic
