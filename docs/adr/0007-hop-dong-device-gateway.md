# ADR 0007 — Hợp đồng Device Gateway ↔ Event & Alarm

- Ngày: 2026-11-20
- Trạng thái: Đã chốt (phiếu G1-00); sửa quy ước lần đọc nền, mất kết nối, lệnh khi chưa kết nối (phiếu G1-01, 2026-11-20 — lý do: KB-08);
  `ConnectionId` đổi sang `Guid` (phiếu DG-01, 2026-11-26)

## Bối cảnh

Luồng B làm Device Gateway (kết nối ADAM, phát hiện thay đổi), luồng A làm Event & Alarm (Ingest, rule, vụ báo động) song song.
Device Gateway không được biết nghiệp vụ và không đọc CSDL (ADR 0002, ArchitectureTests). Cần hợp đồng chốt trước để hai bên làm độc lập
bằng cài đặt giả của phía bên kia.

## Quyết định

Hợp đồng nằm ở `CmsAlarmNext.DeviceGateway.Abstractions` (cả hai phía tham chiếu được):

| Chiều | Kiểu | Ý nghĩa |
|---|---|---|
| Directory → Device Gateway | `IDeviceGatewayConfigurationSource`, `DeviceGatewayConfiguration`, `ConnectionDefinition`, `NodeDefinition` | Danh sách kết nối cần mở; `WatchAsync` trả bản mới khi cấu hình đổi, Device Gateway chỉ khởi động lại kết nối thay đổi |
| Device Gateway → Event & Alarm | `IDeviceSignalSink.PublishAsync(DeviceGatewayEvent)` | Sự kiện: `PointChange`, `ConnectionStatusChange`, `PanelEventReceived`, `TelemetryReceived`, `CommandCompleted` |
| Event & Alarm → Device Gateway | `Core.Ports.IDeviceCommandSender.SendAsync(connectionId, DeviceCommand)` | Lệnh (vd `SetOutputCommand`), trả `CommandResult` |

Quy ước:

- **Lần đọc nền** (sửa bởi G1-01): `PointChange.OldValue == null` (`IsBaseline`) chỉ ở lần kết nối thành công **đầu tiên** của kết nối trong
  một lần chạy Server, và lần đầu sau khi **định nghĩa kết nối đổi** (Host, Port, driver, danh sách node, tham số driver, tắt → bật lại;
  chỉ đổi `PollInterval` thì không). Lần đọc nền chỉ ghi nhận trạng thái thật, không coi là chuyển trạng thái (vùng đang mở lúc khởi động =
  "chưa sẵn sàng", không hú còi — KB-07).
- **Kết nối lại sau lỗi mạng không đọc nền**: Device Gateway so với trạng thái đã biết và phát `PointChange` thường cho mọi điểm khác đi —
  đột nhập xảy ra trong lúc mất kết nối phải báo động (KB-08, giữ hành vi bản cũ). `OccurredAt` khi đó là lúc Server **thấy** thay đổi,
  không phải lúc xảy ra.
- **Đầu vào không lọc nhiễu (debounce) mặc định**: mỗi lần đọc khác lần trước là một `PointChange` — xung ngắn (hàng rào, nút nhấn) phải lọt qua,
  giữ độ trễ ≤ 2 s. Lọc theo điểm (nếu cần) là phiếu riêng.
- `PointChange.Sequence` tăng dần theo kết nối trong một lần chạy Server; dùng để sắp xếp và truy vết, không dùng làm khoá CSDL.
- **Sink không bỏ sự kiện**: hàng đợi đầy thì chờ (áp lực ngược), ghi log cảnh báo; giữ thứ tự theo kết nối; không ném lỗi ra ngoài trừ huỷ khi Server dừng.
  Khi Device Gateway bị chờ, nó tiếp tục so với trạng thái đã phát gần nhất → xung ngắn xảy ra trong lúc chờ có thể không thấy; Ingest phải giữ
  hàng đợi đủ lớn để chịu được CSDL chậm thoáng qua (G1-A4).
- **Lệnh hết giờ = `Unknown`, không phải `Failed`.** Device Gateway đối soát với ảnh chụp trạng thái kế tiếp rồi phát `CommandCompleted` với kết quả cuối.
  Kết nối mất trước khi đối soát → chờ ảnh chụp đầu tiên sau khi kết nối lại; quá 60 s chưa đối soát được → `CommandCompleted` vẫn `Unknown`
  (không đổi thành `Failed`). `CommandCompleted` chỉ phát cho lệnh đã trả `Unknown`.
- **Lệnh gửi khi kết nối đang mất → `Failed` ngay** (chắc chắn chưa tới thiết bị). `Unknown` chỉ khi lệnh có thể đã tới thiết bị (G1-01).
- `ConnectionStatusChange` (G1-01): `Connecting` một lần khi bắt đầu kết nối lần đầu (không phát mỗi lần thử lại); `Connected` khi có ảnh chụp đầu tiên
  sau khi kết nối; `Disconnected` chỉ khi kết nối hỏng và **không kết nối lại được trong 10 s** (mặc định) — hụt một lần đọc hoặc kết nối lại
  nhanh thì không phát gì.
- Mã kết nối (`ConnectionId`) là **`Guid`**, trùng `devices.id` (sửa bởi DG-01, 2026-11-26 — lý do: CSDL khởi tạo lại dùng khoá Guid, DB-02;
  bản trước ghi `long` khớp `bigint identity`). `DeviceGatewayConfiguration.Version` và `PointChange.Sequence` vẫn là `long`.
- Cài đặt `IDeviceSignalSink`, `IDeviceGatewayConfigurationSource` (phía Server) và `IDeviceCommandSender` (cầu nối tới Device Gateway) nằm trong
  Server / Infrastructure — phiếu G1-I1, G1-A2.

OpenAPI: Server phát `/openapi/v1.json` (gói `Microsoft.AspNetCore.OpenApi`) khi không phải Production; Production chỉ khi `OpenApi:Enabled=true`.
Endpoint đặt tên (`WithName`) để client sinh ra có tên phương thức ổn định.

**Hiện trạng sau khi khởi tạo lại repo (DG-01, 2026-11-26):** hợp đồng `DeviceGateway.Abstractions`, lõi `DeviceGateway.Core` và driver ADAM đã có lại
(chuyển từ bản cũ). Chưa có: host ASP.NET / OpenAPI, `Core.Ports.IDeviceCommandSender`, cài đặt sink / nguồn cấu hình phía Server —
làm ở DG-02 (`Ke-hoach-device-gateway.md`) và G1-A5.

## Hệ quả

- Hai luồng làm độc lập: luồng B test `DeviceGateway.Core` với sink giả; luồng A test Ingest với `PointChange` dựng tay.
- Đổi hợp đồng = phiếu loại "Hợp đồng" mới, một luồng làm, gộp vào `main` trước khi luồng kia dùng.

## Tham chiếu

`docs/Lo-trinh-trien-khai.md` mục 6 (G1-00, G1-B2, G1-A4, G1-I1); `docs/Cau-truc-Server-chi-tiet.md` mục 4, 4.1; ADR 0002.
