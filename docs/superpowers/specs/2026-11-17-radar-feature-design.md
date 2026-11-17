# Radar Feature — Design Spec

- วันที่: 2026-11-17
- สถานะ: รอ review
- ขอบเขต: ฟีเจอร์ Radar ของแอปผู้ใช้ (Android ก่อน, iOS ตามหลัง)
- อ้างอิง UI: `docs/cozy-mobile-mock.html` (แท็บ "เรดาร์")

## 1. เป้าหมาย

ให้ผู้ใช้เปิดแท็บเรดาร์แล้วเห็น **ศิลปินที่เล่นคืนนี้ในรัศมีที่เลือก** บนแผนที่ Google พร้อมกรองตามแนวเพลง
และดูรายละเอียดอีเวนต์/ตารางร้านได้จบในหน้าเดียว

**ประสบความสำเร็จเมื่อ:** ผู้ใช้อยู่ในทองหล่อ เปิดแอป เลือกรัศมี 5 กม. + แนว Indie
แล้วเห็นแผนที่พร้อม pin ศิลปินที่เล่นคืนนี้ แตะ pin แล้วเห็นรายละเอียด + ตารางงานร้านนั้น

## 2. สิ่งที่ไม่อยู่ในขอบเขต (รอบนี้)

- ซื้อตั๋ว/จ่ายเงินจากหน้าเรดาร์ (ticketing เป็นฟีเจอร์ถัดไป)
- ตัวกรอง "ร้านที่มีโต๊ะว่าง" (ไม่มีข้อมูลฝั่ง backend — ตัดออกตามที่ตกลง)
- อัปเดตแบบ realtime, แจ้งเตือนเมื่อมีศิลปินใหม่ในรัศมี
- หน้าแผนที่แบบเต็มจอ/ค้นหาย่าน
- ทดสอบ build iOS (ต้องมี Mac — จะทำภายหลัง)
- อัปโหลดรูปศิลปิน/ร้าน (ใช้ URL ใน seed)

## 3. Flow ผู้ใช้

```
เปิดแท็บเรดาร์
 ├─ ขอสิทธิ์ตำแหน่ง (ครั้งแรก)
 │   ├─ อนุญาต → center = GPS
 │   └─ ปฏิเสธ/ไม่พร้อม → center = ทองหล่อ (13.7400, 100.5820) + ป้าย "ตำแหน่งตัวอย่าง"
 ├─ โหลด genres + radar events (รัศมี 5 กม., แนว=ทั้งหมด, คืนนี้)
 │   ├─ แผนที่ Google + วงรัศมี + จุด center + pin รูปศิลปิน
 │   └─ Bottom sheet "เสียงเพลงรอบตัวคุณ"
 ├─ ลากสไลเดอร์รัศมี 1–10 กม. → debounce 400ms → โหลดใหม่
 ├─ แตะ chip แนวเพลง → โหลดใหม่
 ├─ แตะ pin → highlight + sheet เลื่อนไปอีเวนต์นั้น
 ├─ แตะรายการใน sheet → ขยาย detail (ในหน้าเดิม)
 │   └─ detail แสดงอีเวนต์ + ตารางงานถัดไปของร้าน (GetVenueSchedule)
 └─ ปุ่ม locate → กลับ center ปัจจุบัน (หรือทองหล่อถ้าไม่มีสิทธิ์)
```

## 4. Data model ที่ต้องเพิ่ม

| เอนทิตี | field ใหม่ | เหตุผล |
|---|---|---|
| `Genre` (ใหม่) | `GenreId`, `Slug`, `Name`, `SortOrder` | chips ต้องมี id จริงสำหรับกรอง และใช้ต่อกับคอมมูนิตี้ |
| `Artist` | `ImageUrl` (string?, ≤500) | รูปบน pin/ลิสต์ |
| `Venue` | `Area` (string, ≤80) | label "MOON Bar · ทองหล่อ" |
| `Gig` | (ไม่เพิ่ม) | มี `VenueId`, `ArtistIds`, `Date`, `StartsAt`, `EndsAt`, `EndsAtNextDay` อยู่แล้ว |
| `TicketType` | (ไม่เพิ่ม) | ใช้ `Price` คำนวณ `priceFrom` |

**Seed ที่ต้องมี** (เพื่อให้แผนที่มีของจริง): 6 genres, 5 ร้านรอบทองหล่อ (พิกัดจริงโดยประมาณ),
ศิลปิน 6–8 คนพร้อมรูป, gig คืนนี้ 5–6 รายการ + ticket type ราคา, ร้านหนึ่งไม่มีตั๋ว (เข้าฟรี)

**Migration:** ใช้ EF migrations (ครั้งแรกของโปรเจกต์) แทน `EnsureCreated` และ seed ผ่าน `DatabaseBootstrap`

## 5. API contract

### 5.1 `GET /api/v1/radar` (แก้ของเดิม)

Query: `latitude`, `longitude`, `radiusKm` (0.5–50), `genreIds` (ซ้ำได้), `take` (1–100, default 30)

Response `200`:

```json
{
  "success": true,
  "data": {
    "events": [
      {
        "id": "9f0f...",
        "artistId": "a1...",
        "artistName": "LANDOKMAI",
        "artistImageUrl": "https://.../landokmai.jpg",
        "venueId": "56ef...",
        "venueName": "MOON Bar",
        "venueArea": "ทองหล่อ",
        "latitude": 13.7371,
        "longitude": 100.5827,
        "startsAt": "2026-11-17T21:00:00",
        "priceFrom": 450.00,
        "currency": "THB",
        "distanceKm": 1.2,
        "genreIds": ["..."]
      }
    ]
  }
}
```

> `latitude`/`longitude` คือพิกัดของร้าน (Venue) — **เพิ่มระหว่าง implement (Task 7)** เพราะฝั่ง mobile ต้องใช้ตำแหน่ง pin บนแผนที่
> (`RadarEvent` เดิมมีแค่ `distanceKm` ทำให้วาง pin ไม่ได้); ไม่กระทบ field อื่นของ contract

- `priceFrom` = ราคาต่ำสุดของ `TicketType` ของ gig; `null` = เข้าฟรี
- `distanceKm` = Haversine จาก (latitude, longitude) ถึงพิกัดร้าน, ทศนิยม 1 ตำแหน่ง
- เรียงตาม `distanceKm` น้อย→มาก
- **breaking change:** response เดิมคืน `venues[]` — ต้องอัปเดต `CozyApi.SearchRadarAsync` และ `RadarViewModel` ในชุดเดียวกัน

**กฎการกรอง (server):**
1. ร้าน `IsActive = true` และอยู่ใน bounding box ของรัศมี
2. gig ไม่ถูกยกเลิก และ **เริ่มภายในคืนนี้**: `Date + StartsAt` อยู่ใน `[วันนี้ 18:00, พรุ่งนี้ 04:00)` เวลาท้องถิ่น
3. มีศิลปินอย่างน้อย 1 คนใน lineup
4. ถ้าส่ง `genreIds` มา → ต้องมี artist คนใดคนหนึ่งใน lineup ที่มี genre นั้น (intersection ไม่ว่าง)
5. ตัด events ที่ระยะจริง > `radiusKm` (หลังคำนวณ Haversine)

**Error:** ใช้ `CommonErrorCode.ValidationFailed` (100) เมื่อพิกัด/รัศมีไม่ถูกต้อง; `RadarErrorCode.InvalidScope` คงไว้ใช้เมื่อ scope ผิด

### 5.2 `GET /api/v1/genres` (ใหม่ — slice `Genres`)

Response `200`: `{ "success": true, "data": { "genres": [{ "id": "...", "slug": "indie", "name": "Indie" }] } }`

เรียงตาม `SortOrder` — เป็น read-only use case ใหม่ (`GetGenresQuery`) ใน slice `Genres`

### 5.3 `GET /api/v1/venues/{venueId}/schedule` (มีแล้ว)

ใช้ใน detail sheet แสดงตารางงานถัดไปของร้าน (ไม่แก้ contract)

## 6. Mobile architecture

```
Cozy.User.App/Features/Radar/
├── RadarPage.xaml(.cs)          UI + ผูก BindingContext จาก DI
├── RadarViewModel.cs            state: center, radius, genres, events, selected, detail
└── Components/
    ├── RadarMapView.cs          ครอบ MPowerKit map + IMapSurface
    └── RadarEventSheet.xaml     bottom sheet list + detail

Cozy.Mobile.Core/
├── Location/ILocationProvider.cs      GetCurrentAsync() → LocationResult(Granted|Denied|Unavailable)
├── Location/MauiLocationProvider.cs    ห่อ Microsoft.Maui.Devices.Sensors.Geolocation + permission
└── Map/IMapSurface.cs                 SetCenter, SetRadius, SetPins, OnPinSelected
```

- `IMapSurface` ทำให้ ViewModel ไม่ผูกกับ MPowerKit → unit test ได้ และสลับ provider ได้
- `ILocationProvider` ห่อ permission + geolocation; fallback ทองหล่อเมื่อ denied/unavailable
- Pin model: `RadarPin(Guid EventId, double Lat, double Lng, string ImageUrl, string Title, string Subtitle)`
- Debounce รัศมี 400ms ก่อนยิง API (ยกเลิก request เก่าด้วย CancellationToken)

### 6.1 UI states

| สถานะ | สิ่งที่แสดง |
|---|---|
| Loading | skeleton/spinner บนแผนที่ + sheet |
| มีข้อมูล | map + pins + list |
| ไม่มีอีเวนต์ | แผนที่ + ข้อความ "ไม่มีอีเวนต์ในรัศมีนี้ — ลองขยายรัศมี" |
| Error | banner ด้านบน + ปุ่ม "ลองใหม่" (แสดง `ApiResult.Message`) |
| ไม่ได้สิทธิ์ตำแหน่ง | ป้าย "ตำแหน่งตัวอย่าง (ทองหล่อ)" + ปุ่มไปตั้งค่า |
| ไม่มี Google Maps key | แผนที่ถูกซ่อน แสดงเฉพาะลิสต์ + ข้อความแจ้ง (fallback) |

## 7. Testing

**Server (unit):**
- กรองรัศมี: ร้านใน/นอกรัศมี, ทศนิยมระยะทาง
- กรองช่วงคืนนี้: gig 18:00/23:59/03:00 รวม, 17:59/04:00 ไม่รวม
- กรอง genre: ตรง/ไม่ตรง, หลายศิลปินใน lineup
- `priceFrom`: มีหลาย ticket type → เอาต่ำสุด; ไม่มี → null
- `GET /genres` เรียงตาม SortOrder

**Mobile (unit):**
- `RadarViewModel` กับ fake `ICozyApi` + fake `IMapSurface` + fake `ILocationProvider`:
  - denied → center = ทองหล่อ
  - เปลี่ยน genre → เรียก API ด้วย genreIds ที่เลือก
  - เปลี่ยนรัศมี → debounce แล้วเรียกครั้งเดียว
  - error → HasError + ข้อความ
- ไม่มี map จริงใน unit test

**Manual (emulator ที่มี Google Play services):** ดูแผนที่ขึ้น, pin ครบ, ลากรัศมี, แตะ pin, detail, locate

## 8. ความเสี่ยง / สิ่งที่ต้องเตรียม

| ความเสี่ยง | ผลกระทบ | ทางรับมือ |
|---|---|---|
| ยังไม่มี Google Maps API key | แผนที่ไม่ขึ้น | ต้องได้ key + เปิด billing ก่อนทดสอบ; โค้ดอ่าน key จาก config และ fallback เป็น list |
| `MPowerKit.GoogleMaps` 4.0.0 net10 อาจมีปัญหา runtime | build ผ่านแต่ map crash | spike บน emulator ก่อน; ถ้าล้ม → fallback `Microsoft.Maui.Controls.Maps` (Android Google) หรือ WebView |
| emulator ไม่มี Play services | แผนที่ว่าง | ใช้ system image ที่มี Google APIs |
| รูปศิลปินจาก URL ภายนอก (picsum) | offline ไม่มีรูป | ใช้ placeholder ในเครื่องถ้าโหลดไม่ได้ |
| ระยะทาง/เวลาเขตเวลา | ผิดช่วงคืน | ใช้ `Asia/Bangkok` ในการคำนวณหน้าต่างเวลา, เก็บเวลาเป็น local DateOnly/TimeOnly ตามเดิม |
| iOS ยังไม่ทดสอบ | ไม่รู้ว่าใช้ได้จริง | ระบุว่า Android-first; iOS ทำเมื่อมี Mac |

## 9. ลำดับงาน (จะแตกเป็น plan อีกที)

1. **Backend**: Genre + fields ใหม่ + migration + seed → `GET /genres` → Radar query ใหม่ + tests
2. **Mobile data**: contract ใหม่ใน client, `GetGenresAsync`, `ILocationProvider`, `IMapSurface`
3. **Mobile UI**: แผนที่ + pins + รัศมี + chips + sheet + detail + states
4. **Verify**: unit tests ผ่าน, รันบน emulator, ทดสอบ fallback (denied/key missing), อัปเดต docs
