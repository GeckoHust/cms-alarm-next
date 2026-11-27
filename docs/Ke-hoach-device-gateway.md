# Kế hoạch — Module Device Gateway (kết nối ADAM, phát hiện thay đổi, lệnh đầu ra)

> Ngày: 2026-11-26 · Người lập: Claude · Trạng thái: **chủ dự án duyệt phương án 2026-11-26** (chuyển code từ backup, mã kết nối Guid, đợt DG-01 trước). DG-01 xong 2026-11-26, commit `f080609`, đã chạy thật ADAM 192.168.0.168, chờ Codex review. DG-02: commit `c3648b7`, đã chạy thật ADAM 192.168.0.168 (qua cmsnext, chỉ đọc), chờ Codex review.
> Phiếu: `tasks/DG-01-device-gateway-chuyen-code.md`, `tasks/DG-02-device-gateway-noi-server.md`.
> Căn cứ: ADR 0002, ADR 0007, `Cau-truc-Server-chi-tiet.md` mục 4.1, `Kich-ban-nghiep-vu-ban-cu.md` KB-07–KB-10,
> phiếu cũ `tasks/G1-00`, `G1-B1`, `G1-B2` (mục "Kết quả" ghi lại các lần chạy thật).

## 1. Bối cảnh

Vai trò [2] Device Gateway: Server kết nối **trực tiếp** ADAM qua Modbus TCP (ADR 0002), không biết nghiệp vụ, không đọc CSDL.
Nhận cấu hình qua `IDeviceGatewayConfigurationSource`, đẩy sự kiện qua `IDeviceSignalSink`, nhận lệnh đầu ra qua engine.

Hiện trạng (2026-11-26):

| | Repo hiện tại | Backup `cms-alarm-next.bak-20261121`, nhánh `lane/b` |
|---|---|---|
| `DeviceGateway.Abstractions` (hợp đồng G1-00) | Chưa có | Có — mã kết nối `long` |
| `DeviceGateway.Core` (G1-B2): engine, worker, backoff, `ChangeDetector`, đối soát lệnh | Chưa có | Có, 43 test, chưa Codex review |
| `Drivers.Adam` (G1-B1): Modbus TCP tự viết FC01 / FC05 | Chưa có | Có, **đã chạy thật** ADAM-6060 192.168.0.168 ngày 2026-11-20: DI 0–5, DO 16–21 khớp thư viện Advantech |
| `Drivers.Legacy` + `DeviceProbe --compare` | Chưa có | Có — cần `Advantech.Protocol.dll` chép tay (không có trong `lib/silversea/`) |
| Thiết bị trong CSDL | `devices` (Guid `id`, `profile_id`, `host`, `port`, `unit_id`, `poll_interval_ms`, `enabled`, xoá mềm), `device_channels` (DI/DO, NO/NC) — DB-02 | — |
| Server | App WinForms (giao diện Server), chưa có host ASP.NET / Windows Service; `Core/Ports/IDeviceCommandSender` chưa có | — |

## 2. Chủ dự án chốt 2026-11-26

| # | Chốt | Hệ quả |
|---|---|---|
| 1 | **Chuyển code từ `lane/b`**, không viết lại | Giữ kết quả đã chạy thật; rà lại khi chuyển, Codex review lần đầu cho phần này |
| 2 | Mã kết nối **`Guid`** = `devices.id` | Sửa hợp đồng (ADR 0007): mọi `ConnectionId` từ `long` → `Guid`. `DeviceGatewayConfiguration.Version` giữ `long` |
| 3 | **Bỏ `Drivers.Legacy` và `--compare`** | Địa chỉ đã xác nhận trên thiết bị; không cần DLL Advantech; `DeviceProbe` chạy `net10.0`, không cần WinForms |
| 4 | Chia hai đợt: **DG-01** (module độc lập + DeviceProbe + test), **DG-02** (nối vào Server) | DG-01 không sửa Server / Core / Infrastructure |

## 3. DG-01 — chuyển code, đổi mã Guid (phiếu `tasks/DG-01-…`)

Project mới (thư mục `src/DeviceGateway/`, `src/Tools/`, thêm vào `CmsAlarmNext.sln`):

| Project | TFM | Tham chiếu | Nội dung |
|---|---|---|---|
| `CmsAlarmNext.DeviceGateway.Abstractions` | `net10.0` | — | Hợp đồng: `IDeviceDriver`, `DriverSignal` (`PointSnapshot`, `PanelEvent`, `Telemetry`), `DeviceCommand` / `CommandResult`, `DeviceGatewayEvent` (+ 5 loại), `IDeviceSignalSink`, cấu hình |
| `CmsAlarmNext.DeviceGateway.Core` | `net10.0` | Abstractions, `Microsoft.Extensions.Logging.Abstractions` | `DeviceGatewayEngine`, `ConnectionWorker`, `ChangeDetector`, `BackoffPolicy`, `ConnectionDefinitionComparer`, `DriverRegistry`, `DeviceGatewayOptions` |
| `CmsAlarmNext.DeviceGateway.Drivers.Adam` | `net10.0` | Abstractions | `ModbusTcpClient`, `Adam60xxDriver` (khoá `adam60xx`, model Adam6060 / Adam6060W) |
| `CmsAlarmNext.DeviceProbe` (`src/Tools/`) | `net10.0` | Core, Drivers.Adam | `--info`, `--watch`, `--set-output`, `--latency` |
| `CmsAlarmNext.DeviceGateway.Tests` | `net10.0` | Core, Drivers.Adam, `Microsoft.Extensions.TimeProvider.Testing` | Test cũ + test luật phụ thuộc |

Thay đổi so với bản cũ — **chỉ những điểm này**, còn lại giữ nguyên hành vi:

1. `ConnectionId` `long` → `Guid` trong `DeviceGatewayEvent` và 5 loại con, `ConnectionDefinition`, engine (từ điển worker / trạng thái / số thứ tự),
   `ExecuteAsync(Guid connectionId, …)`, log, DeviceProbe (một `Guid` sinh mới mỗi lần chạy, in ra lúc bắt đầu).
2. Bỏ `Drivers.Legacy`, lệnh `--compare`, bộ nạp `Advantech.*` trong DeviceProbe.
3. Luật phụ thuộc (chưa có `ArchitectureTests` trong repo mới — G0-B): test trong `DeviceGateway.Tests` kiểm `Assembly.GetReferencedAssemblies()` —
   `DeviceGateway.*` không tham chiếu `CmsAlarmNext.Core` / `Infrastructure` / `Server*`, không EF Core / Npgsql / WinForms;
   `Drivers.Adam` không tham chiếu `DeviceGateway.Core`. Không thêm gói NetArchTest.
4. Sửa lỗi phát hiện khi rà (nếu có): chỉ lỗi có kịch bản cụ thể, ghi vào phiếu; lỗi thiết kế lớn → dừng, báo chủ dự án.

Gói NuGet thêm vào `Directory.Packages.props` (đã duyệt ở G1-B2, cùng version):
`Microsoft.Extensions.Logging.Abstractions` 10.0.12, `Microsoft.Extensions.TimeProvider.Testing` 10.11.0.

**Chạy thật trên ADAM 192.168.0.168** (`--watch`, `--set-output` có bật DO): **chưa được duyệt** — hỏi chủ dự án ngay trước khi chạy, kèm điều kiện
CMS cũ / AdamNET không kết nối cùng bộ ADAM. Chưa được phép thì DG-01 dừng ở test với Modbus server giả và ghi "chưa kiểm thiết bị".

## 4. DG-02 — nối vào Server (phiếu `tasks/DG-02-device-gateway-noi-server.md` — chi tiết và đề xuất C1–C4 ở phiếu; mục này là phác thảo ban đầu)

Phác thảo:

- **Nguồn cấu hình** (`IDeviceGatewayConfigurationSource`, phía Server): đọc `devices` chưa xoá → `ConnectionDefinition`
  (`ConnectionId = devices.id`, `DriverKey` theo hồ sơ — `ADAM-6060` → `adam60xx`, `Options`: `model`, `nodeId = unit_id`;
  `PollInterval = poll_interval_ms`; `Enabled = enabled`). Theo dõi thay đổi: sau mỗi lần lưu trang Thiết bị (đã có `DeviceChangeSet`) phát bản mới,
  `Version` tăng. Hồ sơ không có driver → bỏ qua kết nối, log cảnh báo (không chặn kết nối khác).
- **Chạy engine trong tiến trình Server** hiện tại (WinForms): `Task` nền + `CancellationToken` khi đóng; chuyển sang `BackgroundService` khi làm host hai chế độ.
- **Trạng thái sống**: sink ghi vào một bảng trạng thái trong bộ nhớ (kết nối, giá trị kênh, lần đọc cuối) → trang Thiết bị (cột trạng thái) và Bản đồ
  (thay nguồn mẫu MAP-04a). Kênh trong `device_channels` ánh xạ theo (`device_id`, DI/DO, `channel_index`); NO / NC áp ở phía Server, không ở Device Gateway.
- **Sự kiện vào bộ luật cảnh báo**: thuộc G1-A4 (Ingest) — DG-02 chỉ chừa cổng, không làm Ingest.
- **Lệnh bật / tắt đầu ra** từ giao diện: thuộc G1-A5 (ghi bền `commandId`, đối soát `Unknown`, kiểm quyền) — DG-02 không làm.

Câu hỏi cho DG-02 (hỏi khi viết phiếu): chạy Device Gateway khi Server mở `--no-db` / dữ liệu mẫu hay không; có cần nút bật / tắt Device Gateway
trên giao diện Server; trang nào hiện trạng thái trước (Thiết bị hay Bản đồ).

## 5. Rủi ro và bẫy

| Rủi ro | Cách xử lý |
|---|---|
| Đổi `long` → `Guid` sót chỗ, test vẫn xanh vì test dùng hằng | Dò `long` trong mọi tệp chuyển sang; test engine dùng hai `Guid` khác nhau cho hai kết nối |
| Record có `IReadOnlyDictionary` / `IReadOnlyList` so theo tham chiếu | Giữ `ConnectionDefinitionComparer` (so nội dung) và test của nó |
| Vòng đọc và lệnh dùng chung socket | Giữ tuần tự hoá trong `ModbusTcpClient`; test lệnh song song vòng đọc |
| Thư viện Advantech đánh số từ 1, giao thức từ 0 | Địa chỉ đã xác nhận 2026-11-20; không đổi hằng địa chỉ khi chuyển code |
| Hai chương trình cùng kết nối một ADAM | DeviceProbe chỉ chạy khi chủ dự án cho phép; không chạy khi Server có Device Gateway (DG-02) đang kết nối cùng bộ |
| `Unknown` bị đổi thành `Failed` | Giữ quy ước ADR 0007 và test lệnh treo / đối soát quá 60 s |
| Build lỗi do `TreatWarningsAsErrors` / analyzer 10.0 khác bản cũ | Sửa cảnh báo tại chỗ, không tắt analyzer |

## 6. Kiểm thử

- `dotnet build CmsAlarmNext.sln` 0 warning; `dotnet test tests\CmsAlarmNext.DeviceGateway.Tests` xanh; chạy lặp 3 lần (không phụ thuộc đồng hồ thật).
- Test toàn solution xanh (không làm hỏng project có sẵn).
- `DeviceProbe --info` chạy; `--set-output` thiếu `--allow-output` → từ chối, mã thoát 1.
- Thiết bị thật: chỉ khi được phép (mục 3).
- Review: Codex theo `docs/reviews/README.md`, thư mục `reviews/2026-11-26-device-gateway/`.
