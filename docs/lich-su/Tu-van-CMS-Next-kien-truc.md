# Tư vấn: CMS Alarm thế hệ mới (CMS Next) — nghiệp vụ, kiến trúc, tận dụng kết nối thiết bị

> Ngày: 2026-11-20 · Trạng thái: **tư vấn / chờ chủ dự án chốt các câu hỏi ở mục 8**
> Phạm vi: chỉ phân tích, chưa tạo repo, chưa viết code. Repo `cms_alarm_x64` hiện tại **không bị sửa**.

---

## 1. Khảo sát hiện trạng — kết nối thiết bị

### 1.1 Cấu trúc kết nối

```
Line (một kết nối vật lý: COM hoặc IP:port)  ──►  IDeviceSource (driver)  ──►  NewStateEvent(DIState[], DOState[])
  └─ Device (NodeID, DeviceModel)                                             │
       └─ InputOutput (IOIndex, NormalState, Deactive/Bypass)                  ▼
            └─ Alarm (luật: âm thanh, email, SMS, Zalo, chụp ảnh, preset, output)
                                                          CMS_MainForm.device_NewStateEvent  (UI thread)
```

- **Hợp đồng driver duy nhất**: `SilverSea.IODevice.IDeviceSource` (DLL đóng). Gồm:
  - kết nối: `Connect(comPortOrIp, baudOrPort)`, `Disconnect()`, `IsConnected`
  - đọc trạng thái: `StartPooling(nodeIds[], models[])`, `StopPooling()`, `IsRunning[]`
  - điều khiển: `SetOutput(node, index, state)`, `PulseOn(...)`
  - sự kiện: `NewStateEvent` (ảnh chụp toàn bộ DI/DO của một node), `NewErrorEvent`
  - thông tin: `GetDeviceChanelInfo(model, ref di, ref do)`
- **Driver nằm ở 2 nơi:**

| Nơi | Driver | Ghi chú |
|---|---|---|
| DLL `SilverSea.IODeviceX64` (net45, x64) | Adam60xx/50xx/40xx/62xx, EBYTE4040, Korenix6550, Soyal AR727CM, Lilin SmartIO, Yotta1860, VHBIODevice, ZKTeco, KCZIO, TSAIO, NhaTheTCD | Phụ thuộc `Advantech.Adam`, `SilverSea.SocketsX64`, WinForms (form test) |
| Mã nguồn trong repo `CMS/` | RISCO LightSYS (`RiscoLightSysCS` + 9 file), Genio, Redscan (UDP), OSM/EBS, HuperLab DVR, VHBIODeviceCMS, UsbRelay, Dahua panel (đang tắt) | **Gắn chặt form chính**: 62 chỗ gọi `CMS_MainForm.configs` (log, tra thiết bị) |

- `Line.Start()` chọn driver bằng chuỗi `if (deviceType == N)` → muốn thêm thiết bị phải sửa nhiều chỗ (`Start`, `GetDeviceChanelInfo`, `Enums`, form cấu hình).
- RISCO có API riêng ngoài `IDeviceSource` (Arm/Disarm theo partition, mute còi, trạng thái partition) → hợp đồng hiện tại **không đủ** cho tủ báo động thật.

### 1.2 Thử nạp driver trên .NET 8 / .NET 10 (đã chạy, 2026-11-20)

Console `net10.0-windows` x64 tham chiếu thẳng `SilverSea.IODeviceX64.dll`, tạo đối tượng từng driver và gọi `GetDeviceChanelInfo`.
**Không kết nối thiết bị nào.**

| Kết quả | Driver |
|---|---|
| Nạp + tạo được, số kênh đúng | Adam62xx/60xx/50xx/40xx, EBYTE4040, Korenix6550, SoyalAR727CM, LilinSmartIOBox, Yotta1860, VHBIODevice, ZKTecoIODevice |
| Lỗi thiếu `System.IO.Ports` (driver cổng COM) | KCZIO, NhaTheTCD, TSAIO — khắc phục bằng NuGet `System.IO.Ports`, chưa thử |

**Chưa kiểm được:** kết nối và polling thật trên .NET 10 (cần thiết bị). API .NET Framework bị gỡ trong .NET mới (`Thread.Abort`,
`BinaryFormatter`, Remoting…) chỉ lộ ra **lúc chạy**, nên mỗi driver phải được thử với thiết bị thật trước khi tin.

### 1.3 Vấn đề nghiệp vụ / kiến trúc của bản hiện tại (không mang sang bản mới)

| # | Hiện trạng | Hệ quả |
|---|---|---|
| 1 | Toàn bộ xử lý sự kiện chạy trên **UI thread** (`BeginInvoke` vào form) | Form treo = báo động treo; không chạy headless được |
| 2 | **Một công tắc ARM toàn hệ thống** (`StaticPool.SystemArming`) | Không có khu vực/partition, không bật tắt theo lịch từng khu vực |
| 3 | Driver gửi **ảnh chụp DI/DO ~3 lần/giây**, form tự so sánh để tìm thay đổi | Phát hiện thay đổi nằm ở UI; không có debounce, số thứ tự, chống trùng |
| 4 | Sự kiện **không có vòng đời** (nhận, xử lý, đóng) và không có leo thang | Không chứng minh được ai đã xử lý báo động nào, lúc nào |
| 5 | `AddNewEvent` dùng `MAX(ID)+1` | Mất sự kiện khi ghi đồng thời (đo: mất 199/240) |
| 6 | Hành động (SMS, email, Zalo, output) chạy **tuần tự trong cùng hàm**, nuốt lỗi | Một kênh chậm làm chậm cả chuỗi; lỗi gửi không được thử lại |
| 7 | Client điều khiển output qua REST Basic Auth bằng **mật khẩu người dùng** giữ trong bộ nhớ | Không có token/phiên, không kiểm quyền theo thiết bị |
| 8 | Không có giám sát chu kỳ (heartbeat) theo thiết bị | Mất kết nối chỉ thể hiện ở icon, không thành sự kiện cần xử lý |

**Điểm tốt nên giữ:** logic "lần đọc nền" sau khởi động (`ApplyStartupBaseline`): vùng đang mở lúc khởi động = *chưa sẵn sàng*,
không hú còi. Cũng giữ luật ưu tiên báo động (`AlarmPriorityComparer`) và giữ báo động cho cảm biến xung ngắn (hàng rào).

---

## 2. Nghiệp vụ đề xuất (góc nhìn hệ thống báo động chuyên nghiệp)

### 2.1 Mô hình đối tượng

```
Khách hàng (Customer)            ← 1 bản ghi nếu chỉ lắp cho một đơn vị; nhiều bản ghi nếu là trung tâm dịch vụ (ARC)
 └─ Địa điểm (Site)              ← địa chỉ, toạ độ, danh bạ khẩn cấp, lịch đóng/mở cửa, kịch bản xử lý
     └─ Khu vực (Area/Partition) ← đơn vị bật/tắt báo động (ARM Away / Stay / DISARM)
         └─ Vùng (Zone)          ← khái niệm logic: "Cửa kho số 2", có loại vùng
              ↕ ánh xạ
Edge (máy gom thiết bị)
 └─ Kết nối (Connection = Line cũ)
     └─ Thiết bị (Device)
         └─ Điểm (Point = kênh DI/DO vật lý)
```

**Tách Zone (logic) khỏi Point (vật lý)** là thay đổi quan trọng nhất. Thay bộ IO hỏng hoặc đổi kênh chỉ cần ánh xạ lại; lịch sử,
luật và sơ đồ vẫn gắn với Zone. Tủ báo động (RISCO, Dahua, tủ qua SIA) tự báo Zone, còn IO thô (Adam, Korenix…) cần ánh xạ Point → Zone.

### 2.2 Loại vùng (Zone type)

Bản hiện tại chỉ có `NormalState` + bypass. Bản mới cần các loại vùng chuẩn của tủ báo động:

| Loại | Hành vi |
|---|---|
| Tức thời (Instant) | Báo động ngay khi khu vực đang ARM |
| Trễ vào/ra (Entry/Exit delay) | Cho thời gian vào tắt báo động hoặc ra khỏi khu vực |
| 24 giờ | Báo động cả khi DISARM (két sắt, kho vũ khí) |
| Cháy (Fire) | Luôn báo động, ưu tiên cao nhất, không bypass bằng thao tác thường |
| Khẩn cấp (Panic / Duress) | Luôn báo động; *duress* báo âm thầm (không hú còi tại chỗ) |
| Chống phá (Tamper) | Luôn báo động |
| Kỹ thuật (Technical) | Mất điện AC, pin yếu, nhiệt độ, ngập nước… → mức cảnh báo, không phải đột nhập |
| Giám sát (Supervisory) | Van nước chữa cháy, cửa thoát hiểm bị chặn… |

### 2.3 Chuẩn hoá mã sự kiện

Mọi nguồn (IO thô, RISCO, Dahua, SIA DC-09, Contact ID qua GSM) đổi về **một bộ mã chung**, nên lấy theo **Contact ID**
(ngành đã quen, tủ nào cũng hỗ trợ). Ví dụ: `110` cháy, `120` khẩn cấp, `121` duress, `130` đột nhập, `137` tamper,
`301` mất AC, `302` pin yếu, `350` lỗi truyền tin, `401/402` tắt/bật báo động bởi người dùng, `570` bypass.
Mỗi sự kiện có thêm: `qualifier` (E = xảy ra / R = phục hồi), khu vực, vùng hoặc người dùng.

→ Luật, báo cáo, app đều xử lý **một ngôn ngữ chung**, không cần biết thiết bị là hãng nào.

### 2.4 Từ sự kiện tới vụ báo động

```
Tín hiệu thô ─► Sự kiện (Event, bất biến, có mã chuẩn) ─► Luật ─► Vụ báo động (Alarm/Incident, có vòng đời)
                                                         └──► Hành động tự động (bật còi, chụp ảnh, gọi preset…)
```

Vòng đời vụ báo động:

```
Mới ──► Đã nhận (khoá cho 1 trực ban) ──► Đang xử lý ──► Đã đóng (mã kết quả bắt buộc)
  │            │                                ▲
  │            └── trả lại hàng đợi ─────────────┘
  └── quá X giây chưa ai nhận ──► Leo thang (trưởng ca → push/SMS → gọi điện)
```

- **Gộp sự kiện**: cùng vùng báo lại trong lúc vụ đang mở → gắn vào vụ đó, không tạo vụ mới (tránh ngập hàng đợi).
- **Phục hồi (restore)**: gắn vào vụ gốc; tùy loại vùng mà vụ tự đóng hay bắt buộc trực ban đóng.
- **Mã kết quả khi đóng**: báo động thật / báo nhầm do người dùng / lỗi thiết bị / thử nghiệm / thời tiết…
  Đây là nguồn dữ liệu để thống kê **tỉ lệ báo nhầm** theo địa điểm (chỉ số quan trọng nhất của trung tâm giám sát).
- **Kịch bản xử lý (Response plan)** theo *loại sự kiện × địa điểm*: danh sách bước bắt buộc (xem camera, gọi chủ nhà theo thứ tự,
  gọi bảo vệ, báo công an/PCCC), ghi kết quả từng bước.
- **Chế độ thử nghiệm (Test mode)**: kỹ thuật bảo trì đặt địa điểm vào chế độ thử N giờ → sự kiện vẫn ghi nhưng không tạo vụ báo động.

### 2.5 Giám sát chu kỳ, lịch, sẵn sàng

- **Heartbeat theo thiết bị/kết nối**: quá hạn → sự kiện `350` có vụ báo động thật, không chỉ đổi màu icon.
  Debounce: mất 1 lần poll không tính; khôi phục → sự kiện phục hồi.
- **Lịch đóng/mở cửa theo khu vực**: tự ARM theo lịch (có cảnh báo trước), hoặc chỉ cảnh báo *quá giờ chưa ARM* / *mở ngoài giờ*.
- **Sẵn sàng khi ARM**: vùng đang mở → từ chối ARM hoặc ARM kèm bypass có ghi nhật ký (giữ đúng tinh thần "lần đọc nền").

### 2.6 Lệnh điều khiển (ARM/DISARM, bật output)

- Mỗi lệnh có `commandId`, người gửi, lý do; trạng thái **Đã gửi → Thành công / Thất bại / Không rõ**.
- **Không rõ ≠ thất bại**: hết thời gian chờ thì đọc lại trạng thái thật của thiết bị để đối soát, không tự gửi lại mù quáng.
- DISARM từ xa và điều khiển output nguy hiểm (khoá cửa, còi) bắt buộc xác nhận lại (PIN/2FA) và ghi nhật ký kiểm toán.

### 2.7 Người dùng và phân quyền

- Vai trò: Quản trị, Trưởng ca, Trực ban, Kỹ thuật, Khách hàng (app), Bảo vệ/Tuần tra (app).
- Phạm vi theo Khách hàng/Địa điểm/Khu vực; **fail-closed**: không có phạm vi = không thấy gì.
- Nhật ký kiểm toán chỉ ghi thêm, không sửa/xoá.

---

## 3. Kiến trúc đề xuất

> **Đã thay bằng quyết định 9 và 10 (mục 8):** một Server 6 vai trò, Server kết nối trực tiếp thiết bị — không có Edge tách riêng.
> Sơ đồ và các mục 3.1–3.4 dưới đây giữ làm lịch sử đề xuất ban đầu.

```
          HIỆN TRƯỜNG / MÁY GOM                                     MÁY CHỦ TRUNG TÂM
┌───────────────────────────────────────┐   MQTT/TLS QoS1   ┌─────────────────────────────────────────┐
│ CMS Edge (Windows Service)            │ ════════════════► │ CMS Server (ASP.NET Core, .NET 10)      │
│  ├ Driver cũ (IDeviceSource) – bọc lại│  sự kiện, trạng   │  ├ Ingest: chống trùng, ghi Event        │
│  ├ Phát hiện thay đổi + debounce      │  thái, heartbeat  │  ├ Rule engine → Alarm (vòng đời)        │
│  ├ Lần đọc nền, ánh xạ Point          │ ◄════════════════ │  ├ Supervision, lịch, leo thang          │
│  ├ Hàng đợi SQLite (store & forward)  │  lệnh (commandId) │  ├ Outbox → SMS / Email / Zalo / Push    │
│  └ Heartbeat                          │                   │  ├ Video: VMS Pro / VMS Core             │
└───────────────────────────────────────┘                   │  ├ REST API + SignalR                    │
  (Receiver SIA DC-09 / Contact ID: một Edge khác,          │  └ PostgreSQL                            │
   cùng hợp đồng, làm sau)                                  └───────────┬─────────────────────────────┘
                                                                        │ REST + SignalR
                                                  ┌─────────────────────┼─────────────────────┐
                                                  Web trực ban/quản trị  App khách hàng/bảo vệ  (tuỳ chọn) vỏ WPF+WebView2
```

### 3.1 Vì sao tách **Edge** riêng (đề xuất chính để tận dụng kết nối hiện có)

1. **Thiết bị cổng COM** (Adam 40xx, KCZIO, USB relay…) chỉ đọc được từ máy cắm cáp → bắt buộc có tiến trình tại chỗ.
2. **Driver cũ dùng lại gần như nguyên vẹn**: Edge chỉ cần gọi đúng `IDeviceSource` như `Line.cs` đang làm.
3. **Cách ly lỗi**: driver DLL đóng treo/crash chỉ làm chết Edge (tự khởi động lại), Server và hàng đợi báo động không bị ảnh hưởng.
4. **Không mất sự kiện khi mất mạng** tới Server: Edge ghi SQLite trước, gửi sau, Server chống trùng theo `edgeId + seq`.
5. Một Server phục vụ **nhiều địa điểm** (nhiều Edge) — đúng mô hình trung tâm giám sát; một đơn vị thì Edge chạy chung máy Server.

### 3.2 Edge chạy .NET gì? — ba phương án

| Phương án | Ưu | Nhược |
|---|---|---|
| **A. Edge `net10.0-windows` dùng thẳng DLL net45** | Một nền tảng cho cả hệ thống | Đã nạp được (mục 1.2) nhưng **chưa thử chạy thật**; lỗi tương thích chỉ lộ lúc chạy, khó dò trong DLL đóng |
| **B. Edge `net48` x64** | Môi trường y hệt bản đang chạy ổn ở khách hàng → rủi ro thấp nhất | Hai runtime trong một hệ thống |
| **C. Viết lại driver trên .NET 10** | Sạch, chạy được Linux | Tốn công; Adam/Modbus dễ, RISCO/Genio đã có mã nguồn, DLL đóng còn lại thì không |

**Đề xuất:** thiết kế lớp **hợp đồng Edge ↔ Server** (`netstandard2.0`) độc lập runtime, rồi:

- Giai đoạn 0: **thử A** trên thiết bị thật — **ADAM-6060** (xem mục 8). Chạy ổn 72 giờ → dùng A cho ADAM-6060; thiết bị khác thử riêng trước khi dùng.
  Lỗi → chuyển **B** mà không phải đổi gì ở Server.
- Về sau chuyển dần từng driver sang **C** khi cần (thiết bị mới, chạy Linux, hoặc DLL có lỗi không sửa được).

### 3.3 Hợp đồng driver mới trong Edge

Bọc `IDeviceSource` cũ bằng một adapter; driver mới viết thẳng theo hợp đồng này:

```csharp
// netstandard2.0 — dùng chung cho Edge net48/net10 và driver mới
public interface IDeviceDriver : IAsyncDisposable
{
    DriverCapabilities Capabilities { get; }          // Inputs, Outputs, Arming, Partitions, ZoneReport, Pulse...
    Task ConnectAsync(ConnectionSettings settings, CancellationToken ct);
    IAsyncEnumerable<DriverSignal> ReadSignalsAsync(CancellationToken ct);   // snapshot DI/DO hoặc sự kiện tủ
    Task<CommandResult> ExecuteAsync(DeviceCommand command, CancellationToken ct); // SetOutput, Pulse, Arm, Disarm...
    Task<DeviceStateSnapshot> ReadStateAsync(CancellationToken ct);           // để đối soát khi lệnh "không rõ"
}
```

- `LegacyDeviceSourceAdapter` biến `NewStateEvent` (ảnh chụp mảng DI/DO) thành `DriverSignal`; Edge tự so sánh, debounce và đánh số thứ tự.
- Chọn driver qua **bảng đăng ký** (registry) theo `driverKey` (`"adam60xx"`, `"risco.lightsys"`…), không dùng `if (deviceType == N)`.
- Driver có mã nguồn trong repo cũ (RISCO, Genio, Redscan, OSM, VHB, UsbRelay, HuperLab) được **chép** sang repo mới.
  Thay 62 chỗ `CMS_MainForm.configs` bằng `ILogger` + tham số cấu hình truyền vào, kèm unit test phân tích khung tin (RISCO đã có cấu trúc tốt để test).
- **Không chạy song song** Edge mới và CMS cũ trên **cùng một thiết bị**: cổng COM là độc quyền, RISCO chỉ cho một phiên.
  Mỗi địa điểm chọn một bên.

### 3.4 Giao tiếp Edge ↔ Server

- **MQTT 5 qua TLS, QoS 1, phiên bền** (đội đã có kinh nghiệm MQTTnet). Broker: MQTTnet nhúng trong Server hoặc EMQX/Mosquitto khi nhiều Edge.
- Topic: `edge/{edgeId}/events`, `edge/{edgeId}/state`, `edge/{edgeId}/heartbeat` (lên); `edge/{edgeId}/commands/{commandId}` (xuống),
  `edge/{edgeId}/commands/{commandId}/result` (lên).
- Edge xác thực bằng chứng chỉ hoặc khoá riêng cấp lúc đăng ký Edge; cấu hình thiết bị do Server đẩy xuống (Edge không tự giữ CSDL cấu hình).
- Không dùng MQTT cho web/app — các client này qua REST + SignalR để kiểm quyền từng người dùng.

### 3.5 Server

- **.NET 10 LTS** (ra 11/2025, hỗ trợ tới 11/2028), ASP.NET Core, chạy Windows Service hoặc Linux/Docker.
- **PostgreSQL duy nhất** (EF Core cho cấu hình, Dapper cho truy vấn nóng); `bigint identity`, `timestamptz`, tham số hoá 100%.
- Bảng `event` lớn nhanh → phân vùng theo tháng (partition) ngay từ đầu, dọn dữ liệu cũ = `DROP PARTITION`.
- **Outbox pattern**: rule engine chỉ ghi "cần gửi SMS/Zalo/push" vào bảng outbox trong **cùng transaction** với vụ báo động;
  worker riêng gửi, có retry/backoff, ghi kết quả. Không còn gửi tuần tự trong luồng xử lý sự kiện.
- Rule engine là mã thuần trong `Domain` (không phụ thuộc DB/MQTT) → unit test được toàn bộ: loại vùng × trạng thái ARM × lịch.

### 3.6 Client

> **Đã thay bằng quyết định 8 (mục 8):** WPF là client chính, web Node.js (BFF), app Flutter. Bảng dưới giữ làm lịch sử đề xuất ban đầu.

| Client | Công nghệ | Đối tượng |
|---|---|---|
| Web trực ban + quản trị | React + TypeScript (Vite), SignalR client, OpenAPI sinh client TS | Trực ban, trưởng ca, quản trị, kỹ thuật |
| App mobile | React Native (Expo), dùng chung client TS | Khách hàng (ARM/DISARM, xem sự kiện, camera), bảo vệ (nhận việc, báo kết quả) |
| Vỏ desktop (tuỳ chọn) | WPF + WebView2 bọc chính trang web | Phòng trực: âm thanh không bị trình duyệt chặn, đa màn hình, ghim cửa sổ khi báo động |
| Sơ đồ ảnh / hàng rào | Canvas/SVG trên web (toạ độ chuẩn hoá 0..1 như `tblMapFence` hiện tại → chuyển dữ liệu thẳng được) | |
| Video | VMS Core xuất WebRTC/HLS; VMS Pro qua API sẵn có | **Rủi ro cần thử sớm**: trình duyệt không phát RTSP |

---

## 4. Cấu trúc repo mới

> **Đã thay bằng [Cau-truc-du-an-cms-alarm-next.md](../Cau-truc-du-an-cms-alarm-next.md).** Cây dưới giữ làm lịch sử.

```
cms-next/
├─ CmsNext.sln
├─ Directory.Build.props            (LangVersion, Nullable, TreatWarningsAsErrors, version chung)
├─ Directory.Packages.props         (quản lý version NuGet tập trung)
├─ src/
│  ├─ Contracts/
│  │  └─ CmsNext.Edge.Contracts           netstandard2.0  — message Edge↔Server, mã sự kiện, DeviceCommand
│  ├─ Edge/
│  │  ├─ CmsNext.Edge.Abstractions        netstandard2.0  — IDeviceDriver, DriverSignal, registry
│  │  ├─ CmsNext.Edge.Drivers.Legacy      net10.0-windows (hoặc net48 nếu phương án B) — adapter IDeviceSource + DLL SilverSea
│  │  ├─ CmsNext.Edge.Drivers.Risco       mã nguồn chép từ repo cũ, bỏ phụ thuộc form
│  │  ├─ CmsNext.Edge.Drivers.Genio / .Redscan / .Osm / ...
│  │  └─ CmsNext.Edge.Host                Windows Service: change detection, debounce, SQLite outbox, MQTT
│  ├─ Server/
│  │  ├─ CmsNext.Domain                   net10.0 — thực thể, máy trạng thái vụ báo động, rule engine (thuần)
│  │  ├─ CmsNext.Application              use case, phân quyền, DTO API
│  │  ├─ CmsNext.Infrastructure           EF Core/Npgsql, MQTT, SMS/Email/Zalo/FCM, VMS Pro/Core
│  │  └─ CmsNext.Server                   ASP.NET Core host: REST, SignalR, background workers
│  └─ Tools/
│     └─ CmsNext.Migrator                 nhập cấu hình + lịch sử từ MONITORINGDB (SQL Server/PostgreSQL cũ)
├─ web/                                    React + TS
├─ mobile/                                 React Native (Expo)
├─ desktop/ (tuỳ chọn)                     WPF + WebView2
├─ tests/
│  ├─ CmsNext.Domain.Tests                 rule engine, vòng đời vụ báo động
│  ├─ CmsNext.Edge.Tests                   change detection, debounce, adapter, khung tin RISCO
│  └─ CmsNext.Server.IntegrationTests      Testcontainers PostgreSQL + MQTT
├─ lib/silversea/                          DLL SilverSea dùng cho Edge (hoặc NuGet nội bộ)
├─ docs/
└─ CLAUDE.md / AGENTS.md                   quy tắc riêng của bản mới
```

---

## 5. Chuyển dữ liệu từ bản cũ

| Bản cũ | Bản mới |
|---|---|
| `tblStation` | Site (hoặc Area, tuỳ cách khách đang dùng — cần xem dữ liệu thật) |
| `tblLine` | Connection (thuộc một Edge) |
| `tblDevice` | Device |
| `tblInputOutput` | Point + Zone (tạo Zone 1-1 từ mỗi đầu vào; loại vùng mặc định = Tức thời) |
| `tblAlarm` | Rule + Response plan + Notification target |
| `tblCamera`, VMS Pro link | Camera (giữ `VMSPRO:{guid}`) |
| `tblMap`, `tblMapDetail`, `tblMapFence` | Floor plan + vị trí Zone (toạ độ chuẩn hoá giữ nguyên) |
| `tblEvent`, `tblImage` | Event lịch sử (chỉ đọc), mã sự kiện quy đổi gần đúng |

Migrator chỉ **đọc** CSDL cũ, chạy được nhiều lần (idempotent), có báo cáo số bản ghi lệch.

---

## 6. Lộ trình

| Giai đoạn | Nội dung | Tiêu chí xong |
|---|---|---|
| 0. Thử nghiệm rủi ro (2–3 tuần) | (1) Edge net10 + DLL SilverSea chạy thật 72 giờ với **ADAM-6060** (thiết bị khác thử sau). (2) Web phát được luồng VMS Core qua WebRTC. (3) Khung repo + CI | Chốt phương án A/B; chốt cách phát video trên web |
| 1. Lõi | Edge (driver cũ), Server (ingest, rule, vụ báo động, supervision), Web trực ban | 1 địa điểm chạy thật song song với CMS cũ (khác thiết bị) |
| 2. Quản trị + chuyển đổi | Cấu hình trên web, Migrator, sơ đồ/hàng rào, video, báo cáo | Chuyển hẳn 1 khách hàng sang bản mới |
| 3. Mobile + thông báo | App khách hàng/bảo vệ, push (FCM/APNs), leo thang | |
| 4. Mở rộng | Receiver SIA DC-09 / Contact ID, dự phòng Server (hot standby), đa khách hàng đầy đủ | |

Trước giai đoạn 1: viết **test mô tả hành vi xử lý sự kiện hiện tại** (lần đọc nền, ưu tiên báo động, bypass, giữ báo động hàng rào)
thành bộ kịch bản; rule engine mới phải chạy qua cùng bộ kịch bản đó.

---

## 7. Rủi ro chính

| Rủi ro | Giảm thiểu |
|---|---|
| DLL SilverSea lỗi lúc chạy trên .NET 10 | Phương án B (Edge net48) — hợp đồng không đổi |
| DLL SilverSea không có mã nguồn để sửa | Ưu tiên viết lại driver C (.NET 10) cho thiết bị phổ biến nhất (Adam = Modbus TCP, dễ) |
| Video trên trình duyệt | Thử nghiệm ở giai đoạn 0; dự phòng: vỏ WPF phát bằng mpv |
| Phạm vi phình to (ARC đầy đủ) | Chốt mục 8.1 trước; thiết kế có Customer/Site ngay từ đầu nhưng làm UI ARC sau |
| Chạy song song hai hệ thống trên cùng thiết bị | Không cho phép; chuyển theo từng địa điểm |

---

## 7b. Quản lý thiết bị IO — giảm thời gian lắp đặt

### Hiện trạng: vì sao thêm thiết bị IO mất nhiều thời gian

Khảo sát `He thong/frmSystemConfiguration.cs` và `Device Properties/*Property.cs`. Thêm **một** bộ Adam6050 (12 DI + 6 DO) cần:

| Bước | Thao tác | Số lần mở form |
|---|---|---|
| 1 | Thêm Line: chọn loại driver theo **chỉ số** combobox, nhập IP/cổng | 1 |
| 2 | Thêm Device: chọn model, nhập NodeID | 1 |
| 3 | Thêm từng IO: tên, IOIndex, loại, trạng thái thường | **18** |
| 4 | Thêm luật báo động cho từng đầu vào: form ~30 trường (âm thanh, email, SMS, Zalo, camera, preset, output…) | **12** (hoặc 1 + "Sao chép cảnh báo") |
| 5 | Kéo từng đầu vào lên sơ đồ | 12 |
| 6 | Không biết kênh nào là cảm biến nào → kích thử từng cảm biến, nhìn cây thiết bị, quay lại sửa tên | nhiều vòng |

**Lỗi đang có ở bản cũ (đã xác minh trên code, chưa sửa):** menu *"Tự động đồng bộ Input/Output"* bật cho **mọi** thiết bị
(`frmSystemConfiguration.cs:241`), nhưng trong `miSyncronizeDevice_Click` (`:688`) nhánh tạo IO theo số kênh nằm **bên trong**
`if (DeviceModel == "GenioAdvance")`. Với Adam, VHB, Korenix…: hàm gọi `DeleteIO(device)` trước → **xóa hết IO, luật báo động và vị trí
trên sơ đồ của thiết bị** (`Configuration.cs:2645`), không hỏi xác nhận, rồi không tạo lại gì. Đây có thể là lý do người dùng phải thêm IO bằng tay
từng cái. Mức P1 (mất cấu hình), dễ xảy ra khi bấm nhầm.

### Đề xuất cho bản mới

**1. Thư viện hồ sơ thiết bị (Device profile) — khai báo bằng dữ liệu, không bằng code**

Mỗi model có một tệp hồ sơ đi kèm driver:

```yaml
driver: adam60xx
model: Adam6050
connection: { type: tcp, defaultPort: 502, pollMs: 300 }
points:
  - { kind: DI, count: 12, namePattern: "DI{n}", defaultZoneType: Instant, normal: Closed }
  - { kind: DO, count: 6,  namePattern: "DO{n}" }
settings:                    # sinh form cấu hình tự động trên web, không viết form riêng cho từng hãng
  - { key: nodeId, type: int, min: 0, max: 255, default: 1 }
discovery: { method: udp-broadcast }   # nếu model hỗ trợ
```

- Chọn model → **tạo sẵn toàn bộ điểm DI/DO** đúng số kênh. Không còn thêm IO từng cái.
- Thêm thiết bị **hãng mới**: viết driver + tệp hồ sơ; giao diện web không phải sửa.
- Kiểm tra đầu vào theo hồ sơ: NodeID trùng, IP trùng, kênh vượt số kênh… báo ngay trên form.

**2. Dò thiết bị tự động (Discovery) từ Edge**

- Thiết bị IP: Edge quét dải mạng (UDP broadcast nếu hãng hỗ trợ, hoặc thử cổng Modbus TCP 502) → danh sách "thiết bị tìm thấy" (IP, MAC, model)
  → bấm **Nhận thiết bị** là tạo xong kết nối + thiết bị + điểm.
- Bus RS485 (Adam 40xx): quét NodeID 0–255 trên cổng COM → liệt kê node trả lời.
- **Cần kiểm:** khả năng dò của từng hãng (Adam 6000 có công cụ dò UDP của Advantech; VHB, Korenix chưa rõ). Hãng không dò được → nhập tay như cũ, nhưng vẫn tạo điểm theo hồ sơ.

**3. Chế độ chạy thử lắp đặt (Walk test) — thay vòng "kích cảm biến rồi đoán kênh"**

Kỹ thuật bật *walk test* cho một thiết bị/khu vực (tạm không tạo vụ báo động, có thời hạn tự tắt):
- Màn hình hiện **trạng thái sống** của từng kênh; kênh nào vừa đổi thì nhấp nháy, xếp lên đầu.
- Kích cảm biến ở hiện trường → kênh sáng lên → gõ tên ("Cửa kho 2"), chọn khu vực và loại vùng ngay tại dòng đó. Dùng được trên điện thoại khi đi kiểm tra.
- Nút **"Lấy trạng thái hiện tại làm trạng thái thường"** khi mọi cửa đang đóng → không phải chọn NormalState từng kênh.
- Bật/tắt thử output ngay trên dòng (có xác nhận).
- Kết thúc: in biên bản nghiệm thu (kênh nào đã kích thử, lúc nào, ai thử) — tài liệu bàn giao cho khách.

**4. Sửa hàng loạt**

- Bảng điểm dạng bảng tính: sửa tên, khu vực, loại vùng, trạng thái thường cho nhiều dòng; dán từ Excel.
- Nhập/xuất **Excel/CSV cả địa điểm** (kết nối, thiết bị, điểm, vùng) → khảo sát làm sẵn ở văn phòng, đến công trình chỉ nhập file.
- **Nhân bản** thiết bị / khu vực / địa điểm (công trình nhiều tầng giống nhau).

**5. Luật báo động theo chính sách, không theo từng đầu vào**

- Luật mặc định theo **loại vùng × khu vực** (ví dụ: mọi vùng *Đột nhập* của khu vực *Kho* → còi kho + camera gần nhất + gọi bảo vệ).
- Người nhận thông báo (SMS/Zalo/email/app) đặt ở **địa điểm/khu vực**, không nhập số điện thoại vào từng luật.
- Từng vùng chỉ cần **ghi đè** khi khác chính sách → 12 form luật thành 0–1 form.

**6. Áp cấu hình không gián đoạn**

- Cấu hình soạn ở Server (có lịch sử phiên bản, ai sửa gì), Edge nhận và áp **chỉ cho kết nối thay đổi** — không khởi động lại mọi Line như bản cũ.
- Thao tác xóa hàng loạt (xóa thiết bị, đồng bộ lại điểm) luôn hiện trước danh sách sẽ mất (điểm, luật, vị trí sơ đồ) và yêu cầu xác nhận;
  đồng bộ lại **giữ** tên/luật của kênh còn tồn tại, chỉ thêm/bớt kênh chênh lệch.

**Ước lượng hiệu quả** (Adam6050, 12 DI + 6 DO, có dò tự động): bước 1–3 còn 1 thao tác "Nhận thiết bị"; bước 4 còn 0 nếu dùng chính sách mặc định;
đặt tên + trạng thái thường làm trong walk test (vốn phải đi kiểm từng cảm biến). Từ ~45 lần mở form xuống còn một màn hình.

---

## 8. Quyết định đã chốt (2026-11-20)

| # | Câu hỏi | Quyết định | Ảnh hưởng tới thiết kế |
|---|---|---|---|
| 1 | Mô hình | **Cả hai**: một đơn vị và trung tâm giám sát dịch vụ | Có Customer/Site và phạm vi quyền theo khách hàng ngay từ schema đầu tiên; một đơn vị = 1 Customer. Giao diện ARC (hợp đồng, danh bạ gọi, lịch từng khách) làm ở giai đoạn 4 |
| 2 | Nguồn tín hiệu giai đoạn 1 | **Chỉ thiết bị đang hỗ trợ** | Giai đoạn 1 chỉ có Edge + driver cũ. Receiver SIA DC-09 / Contact ID để giai đoạn 4, nhưng mã sự kiện chuẩn (mục 2.3) vẫn dùng từ đầu |
| 3 | Thiết bị ưu tiên | **Advantech Adam, VHB Controller IO, Korenix / Lilin / khác** (RISCO không ưu tiên) | Thử nghiệm giai đoạn 0: **chỉ ADAM-6060** (6 DI + 6 relay, Modbus TCP; chốt 2026-11-20). VHB, Korenix, Adam40xx thử sau. Viết lại sang .NET 10 khi cần: Adam trước (Modbus TCP) |
| 4 | Triển khai | **On-prem Windows** | Server + Edge chạy Windows Service; giữ code không phụ thuộc Windows ở Server để chạy được Linux/Docker về sau. Edge mặc định chung máy Server |
| 5 | App mobile | **Khách hàng trước** | Giai đoạn 3: push báo động, ARM/DISARM khu vực, xem sự kiện + camera. App bảo vệ/tuần tra làm sau |
| 6 | Repo mới | **`D:\My Projects\Github\cms-alarm-next`** | Solution `CmsAlarmNext.sln`, namespace gốc `CmsAlarmNext` (thay cho `CmsNext` trong mục 4) |
| 7 | CSDL | **Chỉ PostgreSQL** — không hỗ trợ SQL Server / Access | Không có lớp trừu tượng đa CSDL, không bộ dịch T-SQL. Dùng trực tiếp kiểu PostgreSQL (`timestamptz`, `jsonb`, `bigint identity`, partition theo tháng). Máy dev đang có PostgreSQL 18. Migrator đọc CSDL cũ (SQL Server hoặc PostgreSQL) là ngoại lệ duy nhất cần đọc SQL Server |
| 8 | Công nghệ client | **Server .NET 10; client chính WPF (trực ban + cấu hình); web Node.js (giao diện + BFF gọi API, không truy cập CSDL); app Flutter (khách hàng)** | WPF phát video bằng mpv/VMS Core như bản cũ → không phụ thuộc WebRTC cho phòng trực. OpenAPI sinh client cho C#, TypeScript, Dart. SignalR cho Dart chỉ có thư viện cộng đồng → app nhận báo động qua push. Ba bộ i18n (resx, JSON, ARB). Chi tiết: [Cau-truc-du-an-cms-alarm-next.md](../Cau-truc-du-an-cms-alarm-next.md) |
| 9 | Cấu trúc Server | **6 vai trò trong một service**: Directory, Device Gateway (Edge nhúng), Event & Alarm, Notification & Integration, Media, Client Gateway (2026-11-20) | Dễ cài, chạy độc lập trên một máy nhỏ; vai trò bật/tắt bằng cấu hình, tách được khi cần. Chi tiết: [Cau-truc-Server-chi-tiet.md](../Cau-truc-Server-chi-tiet.md). Mục 3, 3.1, 3.4 (Edge tiến trình riêng) được thay bằng quyết định này |
| 10 | Kết nối thiết bị | **Server kết nối trực tiếp tới từng bộ ADAM qua TCP, không có thiết bị/máy trung gian** (2026-11-20) | "Edge" trong tài liệu này = vai trò Device Gateway trong Server. Bỏ: Edge chạy tách (Remote), MQTT Edge↔Server, outbox SQLite tại Edge, chống trùng `edge_id`, luật cục bộ, project `Contracts`/`Edge.Host`, Edge `net48`/`netstandard2.0`. Mục 3, 3.1–3.4, 4 và mọi chỗ nhắc Edge tách riêng là lịch sử |
| 11 | Tổ chức dự án | **3 project Server (Core / Infrastructure / Server), vai trò là thư mục; web + mobile chung repo; web Fastify (BFF) + React/Vite; bộ cài tự cài PostgreSQL kèm theo** (2026-11-20) | Chi tiết: [Cau-truc-du-an-cms-alarm-next.md](../Cau-truc-du-an-cms-alarm-next.md) |
