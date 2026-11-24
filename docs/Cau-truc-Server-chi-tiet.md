# Cấu trúc chi tiết Server — CMS Alarm Next

> Ngày: 2026-11-20 (viết lại theo 6 vai trò) · Trạng thái: **chủ dự án đã chốt 6 vai trò; phần còn lại chờ duyệt**
> Yêu cầu chủ dự án: giữ 6 vai trò, **dễ triển khai, dễ cài đặt, dễ bảo trì, chạy độc lập được trên một máy nhỏ**.
> Lý do chọn 6 vai trò: [Tu-van-cau-truc-Server-doi-chieu-hang.md](Tu-van-cau-truc-Server-doi-chieu-hang.md).
> **Đã chốt (2026-11-20):** 3 project Server `Core` / `Infrastructure` / `Server`, vai trò là thư mục bên trong; bộ cài tự cài PostgreSQL kèm theo khi máy chưa có.
> **Đã chốt (2026-11-20): Server kết nối trực tiếp tới từng bộ ADAM qua TCP, không có thiết bị hay máy trung gian.**
> Tên cũ "Edge" trong các tài liệu trước = vai trò [2] Device Gateway (code trong Server). Chế độ Edge chạy tách (Remote), MQTT nội bộ,
> chống trùng theo `edge_id` và "luật cục bộ" **đã bỏ** khỏi phạm vi.

---

## 1. Sáu vai trò (đã chốt)

```
[1] Directory                    cấu hình, người dùng, license
[2] Device Gateway               kết nối trực tiếp thiết bị (ADAM qua Modbus TCP), driver
[3] Event & Alarm                sự kiện → báo động, ARM/DISARM, leo thang
[4] Notification & Integration   SMS/Zalo/push, MQTT ngoài, BDTT, REST cũ, bảng LED
[5] Media                        VMS Pro / VMS Core
[6] Client Gateway               REST + SignalR cho WPF, web, app; /federation/v1 cho server khác
[7] Federation (tuỳ chọn)        thêm server khác làm site từ xa, kéo dữ liệu, gửi thao tác — mặc định tắt (ADR 0008, chưa triển khai)
```

## 2. Nguyên tắc để dễ triển khai và chạy trên máy nhỏ

| # | Nguyên tắc | Cụ thể |
|---|---|---|
| D1 | **Một chương trình, một service** | Cả 6 vai trò nằm trong `CmsAlarmNext.Server.exe`, một Windows Service. Không có broker, cache, hàng đợi ngoài nào phải cài thêm |
| D2 | **Chỉ 2 thứ bắt buộc trên máy**: Server + PostgreSQL | VMS Core, web Node.js, modem GSM là **tuỳ chọn** — không cài thì vai trò liên quan tự tắt, phần còn lại vẫn chạy |
| D3 | **Bật/tắt vai trò tuỳ chọn bằng cấu hình** | `Roles: { Media: false, ... }` — vai trò tuỳ chọn ([5] Media, từng kênh của [4]) tắt khi không dùng, phần còn lại vẫn chạy |
| D4 | **Không sửa tệp cấu hình tại công trình** | `appsettings.json` chỉ chứa: chuỗi kết nối CSDL, cổng, vai trò. Mọi cấu hình nghiệp vụ nằm trong CSDL, sửa bằng WPF |
| D5 | **Cài đặt không hỏi kỹ thuật** | Bộ cài tự chọn cổng trống, tự tạo mật khẩu CSDL, tự tạo chứng chỉ HTTPS, tự mở firewall; lần đầu mở WPF có **trình hướng dẫn** (tạo quản trị, nhập license, tạo địa điểm) |
| D6 | **Tự bảo trì** | Tự sao lưu, tự dọn dữ liệu theo hạn và dung lượng ổ, tự xoay log, tự khởi động lại khi lỗi (Windows Service recovery) |
| D7 | **Giới hạn tài nguyên có cấu hình** | Hàng đợi có giới hạn, PostgreSQL cấu hình cho máy nhỏ, giới hạn dung lượng media — không để chạy lâu rồi đầy ổ/hết RAM |
| D8 | **Chẩn đoán một nút bấm** | WPF có màn hình "Tình trạng hệ thống" + nút "Xuất gói hỗ trợ" (log, phiên bản, cấu hình đã che mật khẩu, tình trạng) để gửi kỹ thuật |

## 3. Cấu trúc project

```
src/
├─ Server/
│  ├─ CmsAlarmNext.Core/                   net10.0         logic thuần (không EF, không ASP.NET)
│  │   ├─ Directory/        Customer, Site, Area, Device (cấu hình), Point, Zone, User, Role, Scope, License
│  │   ├─ EventAlarm/       AlarmEvent, EventCode (mã chuẩn Contact ID), RuleEngine, Alarm (vòng đời), Arming, Escalation, Schedule
│  │   ├─ Notification/     NotificationPolicy, Target, Credentials (thẻ, đầu đọc), IntegrationEndpoint
│  │   ├─ Media/            Camera, ZoneCamera, ClipRequest
│  │   ├─ Common/           Entity, Result, Error, Id, TimeProvider
│  │   └─ Ports/            interface do vai trò khác hoặc Infrastructure cài đặt (IDeviceCommandSender, IOutbox, IRealtimePublisher…)
│  │
│  ├─ CmsAlarmNext.Infrastructure/         net10.0         EF Core + Npgsql, outbox, SMS/Email/Zalo/FCM, MQTT ra broker ngoài, BDTT, VMS client, token
│  │   └─ (cùng các thư mục vai trò: Directory/, EventAlarm/, Notification/, Media/, ClientGateway/)
│  │
│  └─ CmsAlarmNext.Server/                 net10.0-windows host: Program.cs, Roles/, Endpoints/, Hubs/, Workers/, Health/, Setup/
│      └─ Roles/            mỗi vai trò một lớp đăng ký: DirectoryRole, DeviceGatewayRole, EventAlarmRole,
│                           NotificationIntegrationRole, MediaRole, ClientGatewayRole — mỗi lớp một tệp, tự đăng ký DI + workers của mình
│
└─ DeviceGateway/                          vai trò [2] — Server nạp trực tiếp, cùng tiến trình
   ├─ CmsAlarmNext.DeviceGateway.Abstractions/   net10.0          SDK driver: IDeviceDriver, DriverSignal (PointSnapshot / PanelEvent / Telemetry),
   │                                                              DeviceCommand, CommandResult, hồ sơ thiết bị
   ├─ CmsAlarmNext.DeviceGateway.Core/           net10.0          ConnectionWorker, ChangeDetector, lần đọc nền, debounce, thực thi lệnh, áp cấu hình
   ├─ CmsAlarmNext.DeviceGateway.Drivers.Adam/   net10.0          Modbus TCP (ADAM-6060 trước)
   └─ CmsAlarmNext.DeviceGateway.Drivers.Legacy/ net10.0-windows  adapter DLL SilverSea
```

**Quy tắc giữa vai trò:** vai trò A cần vai trò B → gọi qua interface trong `Core/Ports` hoặc gửi vào hàng đợi trong bộ nhớ; **không** đọc bảng
của vai trò khác. Device Gateway không tham chiếu `Core`/`Infrastructure` (không biết nghiệp vụ, không đọc CSDL) — cấu hình được [1] đẩy xuống.
`ArchitectureTests` kiểm tự động. Nhờ vậy tắt một vai trò tuỳ chọn (D3) không làm vỡ phần còn lại.

### Vai trò → thành phần

| Vai trò | Core | Infrastructure | Server (workers / endpoints) | Tắt được? |
|---|---|---|---|---|
| [1] Directory | `Directory/` | repository, EF config | `Endpoints/Directory*`, `LicenseCheckWorker` | Không (lõi) |
| [2] Device Gateway | `Ports/IDeviceCommandSender` (interface) | — | `DeviceGatewayHostedService` (chạy `DeviceGateway.Core`; tín hiệu vào hàng đợi `Channel` cho [3]) | Không (lõi) |
| [3] Event & Alarm | `EventAlarm/` | event store (partition tháng), truy vấn hàng đợi báo động | `IngestWorker`, `SiteProcessorWorker`, `SupervisionWorker`, `ScheduleWorker`, `EscalationWorker`, `CommandTimeoutWorker` | Không (lõi) |
| [4] Notification & Integration | `Notification/` | outbox, SMS/Email/Zalo/FCM, MQTT ngoài, BDTT, REST cũ (cổng 6001 tương thích) | `OutboxDispatcherWorker`, `LegacyRestEndpoints` | Từng kênh bật/tắt riêng |
| [5] Media | `Media/` | `VmsProClient`, `VmsCoreClient` | `VmsCoreProcessManager` (tiến trình con + Job Object, như bản cũ) | Có — không có camera thì tắt |
| [6] Client Gateway | quyền fail-closed | token, `SignalRPublisher` | `Endpoints/`, `Hubs/MonitorHub`, OpenAPI | Không |
| [7] Federation | quyền, trạng thái site từ xa | bảng `fed_*`, client `/federation/v1` | worker cho từng site từ xa | Có — mặc định tắt |

Việc chung (không thuộc vai trò): `PartitionMaintenanceWorker`, `BackupWorker`, `RetentionWorker`, `SelfMonitorWorker` (mục 6).

## 4. Luồng chính (tóm tắt)

```
ADAM ◄─Modbus TCP─ [2] Driver → ChangeDetector ──hàng đợi trong bộ nhớ──► [3] Ingest (Point → Zone, mã chuẩn, lưu)
                                                  └► SiteProcessor (tuần tự theo site) → RuleEngine
                                                      └► 1 transaction: alarm + outbox ──► [6] SignalR → WPF
                                                                               └────────► [4] gửi SMS/Zalo/push, lệnh output, [5] clip
[6] WPF thao tác (nhận/đóng/ARM) → [3] (ARM đi qua SiteProcessor) → [2] lệnh có commandId → Succeeded / Failed / Unknown → đối soát
```

Nguyên tắc luồng: tuần tự theo site, outbox có retry, lệnh "không rõ" đối soát lại trạng thái thật. Mỗi kết nối gắn số thứ tự tăng dần cho
tín hiệu để sắp xếp và truy vết trong log (tín hiệu thiết bị không cần bảng chống trùng vì không gửi lại qua mạng; liên kết server chống trùng riêng
theo version và `commandId` — ADR 0008).

### 4.1 Lưu ý khi Server đọc trực tiếp ADAM

| Lưu ý | Thiết kế |
|---|---|
| Mỗi bộ ADAM chỉ một phần mềm đọc | Không để bản cũ, bản mới, tiện ích Advantech cùng kết nối một bộ; chuyển khách theo từng địa điểm |
| **Xung ngắn có thể lọt giữa 2 lần đọc** (chu kỳ 300 ms) — cảm biến hàng rào, nút nhấn | Dòng ADAM-6000 có chế độ đầu vào chốt (latch) / bộ đếm. **Cần kiểm tài liệu ADAM-6060 và thử trên thiết bị thật** trước khi dựa vào; nếu dùng được, driver đọc + xoá chốt mỗi chu kỳ |
| Server phải tới được IP từng ADAM | ADAM ở xa qua VPN/WAN: mất mạng = không đọc được trong thời gian đó (không có bộ đệm tại chỗ) → sự kiện "mất kết nối thiết bị" cho trực ban |
| Khởi động lại / nâng cấp Server | Mọi kết nối ADAM ngắt trong lúc khởi động; sau khởi động chạy lại lần đọc nền |
| Nhiều bộ ADAM | Mỗi bộ một `ConnectionWorker`, kết nối lại có backoff (1→30 s) + jitter để không dồn kết nối cùng lúc |

## 5. Cài đặt

### 5.1 Hai cấu hình triển khai (cùng một bộ cài)

| Cấu hình | Máy | Vai trò bật | Thành phần |
|---|---|---|---|
| **Mini (máy nhỏ, độc lập)** | 1 máy: Server + CSDL + WPF cùng máy | Cả 6 | Server, PostgreSQL, WPF; VMS Core nếu có camera |
| **Chuẩn** | 1 máy chủ + N máy trực | Cả 6 trên máy chủ | + web Node.js nếu cần xem từ xa |

Cả hai: Server kết nối thẳng tới các bộ ADAM trong mạng. Không có máy gom thiết bị trung gian.
Một server có thể thêm server khác làm **site từ xa** (vai trò [7], `Ke-hoach-lien-ket-server.md`); mỗi server vẫn chỉ nối thiết bị của chính nó.

### 5.2 Bộ cài Server (Inno Setup, một tệp)

1. Kiểm tra: Windows 10/11 hoặc Server 2019+ x64, dung lượng ổ, cổng trống.
2. PostgreSQL: dùng bản đã có trên máy (nhập mật khẩu) **hoặc** cài kèm im lặng — chỉ nghe `localhost`, mật khẩu ngẫu nhiên lưu
   mã hoá (DPAPI máy) trong `%ProgramData%\CMSAlarmNext\config\`, áp cấu hình cho máy nhỏ (mục 7).
3. Chép Server (**self-contained**, không bắt cài .NET riêng), VMS Core (tuỳ chọn), web Node.js kèm runtime (tuỳ chọn).
4. Tạo CSDL + chạy migration; đăng ký service, đặt **tự khởi động lại khi lỗi**; mở firewall đúng các cổng đang dùng; tạo chứng chỉ HTTPS tự ký.
5. Cuối cùng gọi `/health/ready` để xác nhận chạy được, hiện kết quả trên màn hình cài.

Bộ cài Desktop (WPF) riêng; cấu hình Mini cài cả hai trên cùng máy. Gỡ cài đặt **giữ** `%ProgramData%` (dữ liệu, sao lưu) trừ khi chọn xoá.

### 5.3 Lần chạy đầu (trình hướng dẫn trong WPF)

Kết nối Server (máy Mini: tự tìm `localhost`) → tạo tài khoản quản trị → nhập license → tạo khách hàng/địa điểm/khu vực
→ dò thiết bị → walk test. Không cần mở tệp cấu hình nào.

### 5.4 Thư mục

```
C:\Program Files\SilverSea\CMS Alarm Next\   server\  web\  vmscore\              chương trình (bộ cài ghi đè)
C:\ProgramData\CMSAlarmNext\                 config\  logs\  backup\  media\  support\   dữ liệu (giữ khi nâng cấp)
```

## 6. Bảo trì

| Việc | Cách hệ thống tự làm |
|---|---|
| Nâng cấp | Chạy bộ cài mới → **tự sao lưu CSDL trước** → dừng service → thay tệp → migration → khởi động → kiểm `/health/ready`. Lỗi migration → khôi phục bản sao lưu vừa tạo, giữ bản cũ chạy |
| WPF lệch phiên bản | Server trả phiên bản tối thiểu; WPF cũ hơn → thông báo và mở bộ cài mới (đặt tại Server, tải qua API) |
| Sao lưu | `pg_dump` hằng ngày giờ cấu hình, giữ N ngày; tuỳ chọn chép sang đường dẫn UNC |
| Dọn dữ liệu | Sự kiện: xoá partition tháng quá hạn; media: xoá cũ nhất khi ổ còn dưới ngưỡng; log: giữ N ngày |
| Tự giám sát (`SelfMonitorWorker`) | Hàng đợi dồn, outbox tồn đọng, worker ngừng, ổ sắp đầy, CSDL chậm, không còn máy trực nào kết nối → **sự kiện hệ thống** vào hàng đợi báo động (trực ban thấy được) |
| Chẩn đoán | `/health/live`, `/health/ready`, trạng thái từng vai trò; WPF "Tình trạng hệ thống"; "Xuất gói hỗ trợ" vào `support\` (không chứa mật khẩu) |
| Log | Serilog, tệp theo ngày, có mã vai trò + siteId/deviceId/alarmId trong mỗi dòng |
| Cấu hình | Lịch sử phiên bản cấu hình trong CSDL; xuất/nhập cả hệ thống ra tệp (chuyển máy, dựng lại) |

## 7. Chạy trên máy nhỏ

| Hạng mục | Thiết kế |
|---|---|
| Server | Một tiến trình; GC để mặc định của .NET 10 (Server GC có DATAS tự co giãn bộ nhớ) — đo trên máy nhỏ, RAM cao thì chuyển Workstation GC bằng cấu hình, không sửa code; số SiteProcessor = số nhân CPU, tối thiểu 2 |
| Hàng đợi | `Channel` có giới hạn; đầy → log + sự kiện hệ thống, không phình RAM |
| PostgreSQL | Áp cấu hình máy nhỏ (`shared_buffers`, `work_mem`, `max_connections` thấp); bảng sự kiện partition để truy vấn và xoá nhanh |
| Media | VMS Core chỉ chạy khi có camera; clip báo động có hạn dung lượng |
| Giao diện | WPF cùng máy dùng `localhost`, không cần web Node.js |
| Mục tiêu cấu hình tối thiểu | **Chưa có số liệu** — đề xuất đo trên máy mini PC (4 nhân, 8 GB RAM, SSD) với 1 ADAM-6060 + 4 camera rồi mới công bố |

## 8. Kiểm thử để bảo đảm "dễ cài, dễ bảo trì"

- Cài sạch trên máy ảo Windows mới (không .NET, không PostgreSQL) → hướng dẫn lần đầu → nhận sự kiện từ thiết bị giả: **tự động hoá trong CI**.
- Nâng cấp từ bản trước có dữ liệu mẫu; nâng cấp lỗi migration giữa chừng → kiểm khôi phục.
- Tắt từng vai trò tuỳ chọn ([2], [4] từng kênh, [5]) → phần còn lại vẫn chạy.
- Rút mạng / tắt PostgreSQL / đầy ổ → có sự kiện hệ thống, tự hồi phục khi hết lỗi.

## 9. Cần chủ dự án chốt

1. ~~3 project hay 4 lớp~~ — **đã chốt 3 project** (2026-11-20).
2. ~~Bộ cài tự cài PostgreSQL kèm theo~~ — **đã chốt: có** (2026-11-20). Khách yêu cầu dùng PostgreSQL sẵn có vẫn chọn được trong bộ cài.
3. Web Node.js là **thành phần tuỳ chọn** của bộ cài (máy Mini không cài) — đồng ý?
