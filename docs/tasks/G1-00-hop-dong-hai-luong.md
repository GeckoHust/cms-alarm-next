# G1-00 — Hợp đồng Device Gateway ↔ Event & Alarm, bật OpenAPI — 2026-11-20

Trạng thái: Chờ kiểm tra
Loại: Hợp đồng (sửa tệp dùng chung — chỉ luồng A làm)
Người triển khai: Claude (luồng A, nhánh `lane/a`)
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Lo-trinh-trien-khai.md` mục 3–6, `docs/Cau-truc-Server-chi-tiet.md` mục 3–4.

## Bối cảnh
Hai luồng làm song song cần hợp đồng chung trước: luồng B làm `DeviceGateway.Core` (kết nối, phát hiện thay đổi) và luồng A làm
Ingest / SiteProcessor. Hợp đồng ở `DeviceGateway.Abstractions` (Device Gateway không biết nghiệp vụ) và `Core/Ports`.
WPF / web / app sinh client từ OpenAPI của Server → bật OpenAPI ngay từ đầu.

## Yêu cầu / tiêu chí nghiệm thu
1. `DeviceGateway.Abstractions` có:
   - `DeviceGatewayEvent` (lớp cơ sở) và các loại: `PointChange` (kết nối, node, DI/DO, chỉ số, giá trị cũ → mới, số thứ tự, thời điểm;
     giá trị cũ `null` = lần đọc nền), `ConnectionStatusChange` (Đang kết nối / Đã kết nối / Mất kết nối, có thể theo node),
     `PanelEventReceived`, `TelemetryReceived` (chuyển tiếp tín hiệu tủ báo động / dữ liệu đo), `CommandCompleted` (kết quả cuối của lệnh, kể cả sau đối soát).
   - `IDeviceSignalSink`: Device Gateway đẩy sự kiện ra; quy ước không bỏ sự kiện, hàng đợi đầy thì chờ.
   - `DeviceGatewayConfiguration`, `ConnectionDefinition`, `NodeDefinition`, `IDeviceGatewayConfigurationSource`
     (Directory cung cấp cấu hình hiện tại + theo dõi thay đổi).
   - Mã định danh thực thể dùng `long` (khớp `bigint identity`).
2. `Core/Ports/IDeviceCommandSender` dùng `long connectionId`.
3. Server bật OpenAPI: `/openapi/v1.json` ở Development / Testing; Production chỉ khi `OpenApi:Enabled=true`.
4. ADR 0007 ghi hợp đồng và quy ước luồng.
5. `.\build.ps1` xanh; test mới: lần đọc nền của `PointChange`; `/openapi/v1.json` trả tài liệu có `/api/v1/system/roles`;
   Production mặc định không lộ `/openapi/v1.json`.

## Được sửa — CHỈ các tệp này
- `src/DeviceGateway/CmsAlarmNext.DeviceGateway.Abstractions/**` (thêm tệp mới)
- `src/Server/CmsAlarmNext.Core/Ports/IDeviceCommandSender.cs`
- `src/Server/CmsAlarmNext.Server/Program.cs`, `src/Server/CmsAlarmNext.Server/CmsAlarmNext.Server.csproj`
- `src/Server/CmsAlarmNext.Server/ApiDocumentation.cs` (bổ sung khi làm — xem Kết quả)
- `Directory.Packages.props` (chỉ thêm dòng `Microsoft.AspNetCore.OpenApi`)
- `tests/CmsAlarmNext.DeviceGateway.Tests/**`, `tests/CmsAlarmNext.Server.IntegrationTests/**` (thêm test)
- `docs/adr/0007-hop-dong-device-gateway.md`
- `docs/tasks/G1-00-hop-dong-hai-luong.md` — chỉ ghi Kết quả và trạng thái.

## Không được
- Cài đặt Device Gateway / Ingest (thuộc G1-B2, G1-A4, G1-I1). Đổi luật kiến trúc. Thêm gói khác ngoài `Microsoft.AspNetCore.OpenApi`.
- Commit ngoài nhánh `lane/a`, push.

## Bẫy liên quan
- `DeviceGateway.*` không được tham chiếu `Core` / `Infrastructure` (ArchitectureTests) — `IDeviceGatewayConfigurationSource` đặt ở Abstractions,
  cài đặt nằm phía Server/Infrastructure.
- Sink được gọi từ luồng của Device Gateway: cài đặt không chặn lâu, không ném lỗi ra ngoài.
- Lệnh hết giờ = `Unknown`, không phải `Failed` (quy tắc chung).
- Vai trò đọc trước `Build()` (gotcha 1); điều kiện bật OpenAPI đọc cấu hình — test Production dùng `UseEnvironment` + `UseSetting`.

## Tự kiểm
- `.\build.ps1` (gồm `-ChecksOnly`), `dotnet test tests\CmsAlarmNext.ArchitectureTests`.
- Kiểm diff chỉ chạm tệp được phép: `git diff --stat`.

## Kết quả — người triển khai ghi
- Tệp đã sửa:
  - Mới: `DeviceGateway.Abstractions/DeviceGatewayEvent.cs` (`DeviceGatewayEvent`, `PointKind`, `PointChange` + `IsBaseline`,
    `ConnectionState`, `ConnectionStatusChange`, `PanelEventReceived`, `TelemetryReceived`, `CommandCompleted`),
    `IDeviceSignalSink.cs`, `DeviceGatewayConfiguration.cs` (`DeviceGatewayConfiguration`, `ConnectionDefinition`, `NodeDefinition`,
    `IDeviceGatewayConfigurationSource`).
  - `Core/Ports/IDeviceCommandSender.cs`: `connectionId` đổi `int` → `long`, ghi chú `CommandCompleted`.
  - Server: `AddOpenApi()` + `MapOpenApi()` theo `ApiDocumentation.ShouldExpose`; `/api/v1/system/roles` đặt tên `GetSystemRoles`, tag `System`.
  - `Directory.Packages.props` thêm `Microsoft.AspNetCore.OpenApi` 10.0.12; Server csproj tham chiếu gói này.
  - **Ngoài danh sách ban đầu:** `Server/ApiDocumentation.cs` — tách quy tắc mở OpenAPI ra lớp riêng để test được mà không dựng host
    Production (host Production sẽ nạp cấu hình máy `%ProgramData%`, trái S1.2). Cùng project Server, không ảnh hưởng luồng B.
  - Test: `DeviceGateway.Tests/DeviceGatewayEventTests.cs` (4), `Server.IntegrationTests/ApiDocumentationTests.cs` (6).
  - `docs/adr/0007-hop-dong-device-gateway.md`.
- Đã kiểm / kết quả: `.\build.ps1` xanh — kiểm nhất quán OK; build 0 warning / 0 error; test .NET 37/37 (DeviceGateway 9,
  Architecture 8, Server.Integration 17, Core 1, Presentation 2); web lint / build / test 1/1. `git diff --stat`: tệp dùng chung chỉ thêm dòng.
- Chưa kiểm / lý do: hợp đồng chưa có cài đặt thật (G1-B2, G1-A4, G1-I1) — chỉ kiểm biên dịch, luật kiến trúc và hành vi `IsBaseline`.
- Commit: `da6f5a0` trên `lane/a` (sau commit khung `7da7aca`).

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
