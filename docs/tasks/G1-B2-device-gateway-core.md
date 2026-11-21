# G1-B2 — DeviceGateway.Core: kết nối, phát hiện thay đổi, thực thi lệnh — 2026-11-20

Trạng thái: Chờ kiểm tra
Loại: Tính năng
Người triển khai: Claude (luồng B, nhánh `lane/b`)
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/adr/0007-hop-dong-device-gateway.md` (đã sửa bởi G1-01), `docs/Kich-ban-nghiep-vu-ban-cu.md` KB-07–KB-10,
`docs/Cau-truc-Server-chi-tiet.md` mục 4.1.

## Bối cảnh
Lõi Device Gateway chạy trong tiến trình Server (G1-I1 nối vào). Không biết nghiệp vụ, không đọc CSDL: nhận cấu hình qua
`IDeviceGatewayConfigurationSource`, đẩy sự kiện qua `IDeviceSignalSink`, nhận lệnh qua phương thức của engine (G1-I1 cài
`IDeviceCommandSender` gọi vào). Driver thật (ADAM) là G1-B1 — phiếu này test bằng driver giả.

## Yêu cầu / tiêu chí nghiệm thu
1. `DeviceGatewayEngine`: áp cấu hình theo `WatchAsync`; mỗi kết nối bật một `ConnectionWorker`; chỉ khởi động lại kết nối có thay đổi
   (so sánh theo nội dung, kể cả `Options` và `Nodes`). Đổi định nghĩa ngoài `PollInterval` → lần đọc nền mới; chỉ đổi `PollInterval` → giữ
   trạng thái đã biết. Kết nối bị tắt / xoá → dừng worker, giải phóng driver.
2. `ConnectionWorker`: kết nối lại với backoff 1 → 2 → 4 … → 30 s, jitter ±20 %; trễ khởi động ngẫu nhiên 0–1 s để nhiều kết nối không
   dồn cùng lúc; kết nối có thời gian chờ; không đọc được tín hiệu quá `3 × PollInterval + 2 s` → coi là mất kết nối.
3. Sự kiện kết nối đúng ADR 0007: `Connecting` một lần lúc bắt đầu; `Connected` khi có ảnh chụp đầu tiên (không lặp lại nếu chưa phát
   `Disconnected`); `Disconnected` một lần khi không kết nối lại được trong 10 s.
4. `ChangeDetector`: lần đọc nền (`OldValue = null`) chỉ lần đầu; kết nối lại → so với trạng thái đã biết (KB-08); không lọc nhiễu —
   xung ngắn ngoài/vào/ngoài phát hai `PointChange`. `Sequence` tăng dần theo kết nối, không về 0 khi kết nối lại / đổi cấu hình.
5. Lệnh: kết nối chưa sẵn sàng → `Failed` ngay; driver treo quá thời gian chờ hoặc lỗi giữa chừng → `Unknown`; lệnh `Unknown` loại
   `SetOutputCommand` đối soát với ảnh chụp thứ hai nhận sau khi lệnh trả về → `CommandCompleted` Succeeded/Failed; quá 60 s → `CommandCompleted` Unknown.
6. `PanelEvent` / `Telemetry` từ driver được chuyển tiếp thành `PanelEventReceived` / `TelemetryReceived`.
7. Worker không chết im lặng: lỗi bất ngờ (driver, sink) ghi log kèm `ConnectionId` rồi tiếp tục vòng kết nối lại.
8. Test bằng driver giả + thời gian giả cho từng mục trên (rút kết nối, xung ngắn, lệnh treo, đổi cấu hình). `.\build.ps1 -SkipWeb -SkipMobile` xanh.

## Được sửa — CHỈ các tệp này
- `src/DeviceGateway/CmsAlarmNext.DeviceGateway.Core/**` (thêm tệp; csproj thêm tham chiếu gói)
- `tests/CmsAlarmNext.DeviceGateway.Tests/**` (thêm test; csproj thêm tham chiếu gói)
- `Directory.Packages.props` — chỉ thêm 2 dòng: `Microsoft.Extensions.Logging.Abstractions` 10.0.12 (log trong Core),
  `Microsoft.Extensions.TimeProvider.Testing` 10.11.0 (phát hành 2026-10-14; `FakeTimeProvider` cho test)
- `docs/tasks/G1-B2-device-gateway-core.md` — chỉ ghi Kết quả và trạng thái.

## Không được
- Sửa `DeviceGateway.Abstractions` (hợp đồng), Server, driver ADAM (G1-B1), `DeviceProbe`.
- Tham chiếu Core / Infrastructure / Server từ DeviceGateway (ArchitectureTests).
- Kết nối thiết bị thật. Commit ngoài `lane/b`, push.

## Bẫy liên quan
- Record có `IReadOnlyDictionary` / `IReadOnlyList` so sánh theo tham chiếu → tự so nội dung khi phát hiện cấu hình đổi.
- Lệnh và vòng đọc dùng chung một driver đồng thời → driver (G1-B1) phải tự tuần tự hoá truy cập socket; ghi vào phiếu G1-B1.
- Ảnh chụp đang đọc lúc lệnh vừa trả về có thể đã đọc trước khi lệnh có hiệu lực → đối soát với ảnh chụp **thứ hai**.
- Sink có thể chờ lâu (áp lực ngược) — không giữ khoá khi gọi sink.
- `Unknown` không bao giờ đổi thành `Failed` vì hết giờ (quy tắc chung).

## Tự kiểm
- `.\build.ps1 -SkipWeb -SkipMobile` (gồm ArchitectureTests); `git diff --stat` chỉ các tệp trên.

## Kết quả — người triển khai ghi
- Tệp đã sửa:
  - Mới trong `DeviceGateway.Core`: `DeviceGatewayEngine` (áp cấu hình, so nội dung, chuyển lệnh; nguồn cấu hình lỗi → giữ kết nối, theo dõi lại
    có backoff), `ConnectionWorker` (kết nối / kết nối lại, đọc tín hiệu, `Connecting`/`Connected`/`Disconnected`, lệnh + đối soát),
    `ChangeDetector`, `BackoffPolicy` (trần 30 s kể cả sau jitter), `ConnectionDefinitionComparer`, `ConnectionRuntimeState`, `DeviceGatewayOptions`.
  - `Core.csproj` + `Microsoft.Extensions.Logging.Abstractions`; `DeviceGateway.Tests.csproj` + `Microsoft.Extensions.TimeProvider.Testing`;
    `Directory.Packages.props` thêm 2 dòng (không sửa dòng có sẵn).
  - Test mới: `DeviceGatewayEngineTests` (17), `CoreUnitTests` (ChangeDetector, BackoffPolicy, ConnectionDefinitionComparer), `Fakes/FakeDevices.cs`.
- Đã kiểm / kết quả:
  - `.uild.ps1 -SkipWeb -SkipMobile` xanh: 0 warning, test 71/71 (DeviceGateway 43, Architecture 8, Server.Integration 17, Presentation 2, Core 1).
  - Thử làm hỏng có chủ đích: đọc nền lại sau mỗi lần kết nối lại → 2 test KB-08 / mất kết nối lâu **fail** như mong đợi; trả code → xanh.
  - Chạy lặp 3 lần test DeviceGateway: xanh cả 3 (test dùng `FakeTimeProvider`, không phụ thuộc đồng hồ thật).
- Chưa kiểm / lý do:
  - Chưa chạy với thiết bị thật / driver ADAM (G1-B1) và chưa nối vào Server (G1-I1).
  - `Connected` phát ở **tín hiệu đầu tiên** (ảnh chụp với thiết bị IO); driver tủ báo động đẩy sự kiện (GĐ3) cần phát tín hiệu sống
    sau khi kết nối, nếu không sẽ không có `Connected` — ghi lại cho phiếu driver GĐ3.
  - Lệnh đang chờ đối soát khi kết nối dừng / đổi cấu hình (kể cả chỉ đổi chu kỳ đọc) kết thúc ngay với `Unknown`, không chuyển sang worker mới.
- **Ghi cho G1-B1 (bẫy):** vòng đọc và lệnh gọi cùng một driver đồng thời → driver ADAM phải tự tuần tự hoá truy cập socket Modbus;
  `ConnectAsync` / `ReadSignalsAsync` phải tôn trọng `CancellationToken` (worker bỏ chờ sau `ConnectTimeout` / im lặng quá `3 × PollInterval + 2 s`).
- Commit: `cb0c70a` trên `lane/b` (sau G1-01 `03fd904`).

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
