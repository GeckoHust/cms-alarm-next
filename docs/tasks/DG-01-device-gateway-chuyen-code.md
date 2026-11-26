# DG-01 — Device Gateway: chuyển code từ backup, mã kết nối Guid — 2026-11-26

Trạng thái: Chờ kiểm tra
Loại: Tính năng + Hợp đồng (đổi kiểu `ConnectionId`)
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-device-gateway.md` (mục 2, 3, 5), `docs/adr/0007-hop-dong-device-gateway.md`,
phiếu cũ `G1-00`, `G1-B1`, `G1-B2` (mục "Bẫy" và "Kết quả").
Nguồn code (**chỉ đọc**): `D:\My Projects\Github\cms-alarm-next.bak-20261121`, nhánh `lane/b` — lấy bằng `git show lane/b:<đường dẫn>`, không checkout,
không sửa repo backup.

## Bối cảnh
Repo khởi tạo lại 2026-11-21 nên chưa có Device Gateway. Bản cũ (G1-00, G1-B1, G1-B2) đã chạy thật với ADAM-6060 nhưng dùng mã kết nối `long`,
trong khi CSDL hiện tại (DB-02) dùng `devices.id` kiểu Guid. Chủ dự án duyệt 2026-11-26: chuyển code, đổi sang Guid, bỏ `Drivers.Legacy`.
Đợt này chưa nối vào Server (DG-02).

## Yêu cầu / tiêu chí nghiệm thu
1. Có 4 project + 1 project test theo bảng mục 3 của kế hoạch, thêm vào `CmsAlarmNext.sln` (thư mục giải pháp `src/DeviceGateway`, `src/Tools`, `tests`).
   Mọi project `net10.0`.
2. Hành vi giữ như bản cũ (ADR 0007): lần đọc nền chỉ lần đầu / sau khi định nghĩa đổi; kết nối lại so với trạng thái đã biết (KB-08); không lọc nhiễu;
   `Connecting` / `Connected` / `Disconnected` (10 s); backoff 1 → 30 s + jitter; lệnh khi chưa kết nối → `Failed`, treo → `Unknown`, đối soát với ảnh chụp
   thứ hai, quá 60 s vẫn `Unknown`; ADAM DI coil 0–5, DO coil 16–21, FC01 / FC05.
3. `ConnectionId` là `Guid` ở mọi nơi (sự kiện, cấu hình, engine, DeviceProbe). Không còn `long connectionId` trong `src/DeviceGateway/**`.
   `DeviceGatewayConfiguration.Version` giữ `long`.
4. Không có `Drivers.Legacy`, `--compare`, bộ nạp DLL Advantech. DeviceProbe giữ `--info`, `--watch`, `--set-output`, `--latency`;
   không lệnh nào ghi thiết bị khi thiếu `--allow-output`. DeviceProbe dùng một `Guid` sinh mới mỗi lần chạy, in ra lúc bắt đầu.
5. Test luật phụ thuộc (theo assembly tham chiếu, không thêm gói): `DeviceGateway.*` không tham chiếu `CmsAlarmNext.Core`, `CmsAlarmNext.Infrastructure`,
   `CmsAlarmNext.Server*`, EF Core, Npgsql, WinForms; `Drivers.Adam` không tham chiếu `DeviceGateway.Core`.
6. Toàn bộ test cũ của `DeviceGateway.Tests` chuyển sang và xanh; thêm test hai kết nối `Guid` khác nhau không lẫn trạng thái / số thứ tự.
7. ADR 0007: ghi `ConnectionId` là `Guid` = `devices.id` (lý do: DB-02), thay dòng `long`; ghi chú phần OpenAPI / `IDeviceCommandSender` chưa có trong repo mới
   (làm ở DG-02 / G1-A5). Không đổi các quy ước khác.
8. `dotnet build CmsAlarmNext.sln` 0 warning / 0 error; `dotnet test CmsAlarmNext.sln` xanh.

## Được sửa — CHỈ các tệp này
- `src/DeviceGateway/CmsAlarmNext.DeviceGateway.Abstractions/**` (mới)
- `src/DeviceGateway/CmsAlarmNext.DeviceGateway.Core/**` (mới)
- `src/DeviceGateway/CmsAlarmNext.DeviceGateway.Drivers.Adam/**` (mới)
- `src/Tools/CmsAlarmNext.DeviceProbe/**` (mới)
- `tests/CmsAlarmNext.DeviceGateway.Tests/**` (mới)
- `CmsAlarmNext.sln` — chỉ thêm project và thư mục giải pháp
- `Directory.Packages.props` — chỉ thêm 2 dòng: `Microsoft.Extensions.Logging.Abstractions` 10.0.12, `Microsoft.Extensions.TimeProvider.Testing` 10.11.0
- `docs/adr/0007-hop-dong-device-gateway.md` — theo yêu cầu 7
- `docs/Ke-hoach-device-gateway.md` — chỉ dòng trạng thái đầu tệp
- `docs/tasks/DG-01-device-gateway-chuyen-code.md` — chỉ ghi Kết quả và trạng thái

## Không được
- Sửa Server, Server.Ui, Core, Infrastructure, project test có sẵn; nối Device Gateway vào Server (DG-02).
- Thêm gói khác ngoài 2 gói trên; thêm / chép DLL Advantech.
- Sửa repo backup (`cms-alarm-next.bak-20261121`).
- **Kết nối thiết bị thật khi chủ dự án chưa cho phép trong phiên đang làm.** Được phép thì: chỉ 192.168.0.168, CMS cũ / AdamNET không kết nối cùng bộ,
  bật DO chỉ qua `--set-output` / `--latency` có `--allow-output`, trả DO về off sau khi thử.
- Commit khi chủ dự án chưa yêu cầu; push.

## Bẫy liên quan
- Đổi `long` → `Guid`: dò cả từ điển, `ActiveConnectionIds`, định dạng log (`{ConnectionId}`), dữ liệu test dùng hằng số.
- Record chứa `IReadOnlyDictionary` / `IReadOnlyList` so theo tham chiếu — giữ `ConnectionDefinitionComparer`.
- Vòng đọc và lệnh gọi cùng driver đồng thời — `ModbusTcpClient` tự tuần tự hoá; `ConnectAsync` / `ReadSignalsAsync` tôn trọng `CancellationToken`.
- Ảnh chụp đang đọc lúc lệnh trả về có thể đọc trước khi lệnh có hiệu lực → đối soát với ảnh chụp **thứ hai**.
- Không giữ khoá khi gọi sink (áp lực ngược). `Unknown` không bao giờ đổi thành `Failed` vì hết giờ.
- `TreatWarningsAsErrors` + `AnalysisLevel 10.0`: sửa cảnh báo tại chỗ, không tắt analyzer / `NoWarn`.
- Tệp `.cs/.csproj/.md/.sln` CRLF; Write tool tạo LF → chuyển CRLF sau khi ghi (memory: bash `sed -i` làm mất CRLF).
- Test dùng `FakeTimeProvider`, không `Task.Delay` thật; Modbus server giả chỉ nghe loopback.

## Tự kiểm
- `dotnet build CmsAlarmNext.sln` (0 warning); `dotnet test CmsAlarmNext.sln`; `dotnet test tests\CmsAlarmNext.DeviceGateway.Tests` lặp 3 lần.
- Thử làm hỏng có chủ đích: thêm tạm tham chiếu `Drivers.Adam` → `DeviceGateway.Core` ⇒ test luật phụ thuộc đỏ; trả lại.
- `dotnet run --project src\Tools\CmsAlarmNext.DeviceProbe -- --info`; `--set-output 0 on --host 127.0.0.1` (thiếu `--allow-output`) ⇒ mã thoát 1, không kết nối.
- `git grep -n "long connectionId\|long ConnectionId" -- src/DeviceGateway` rỗng.
- `git status` / `git diff --stat`: chỉ tệp trong danh sách "Được sửa"; CRLF đúng.
- Thiết bị thật (chỉ khi được phép): `--watch --seconds 10` thấy `Connected` + 12 điểm đọc nền; `--set-output 0 on` rồi `off` đọc lại đúng.

## Kết quả — người triển khai ghi
- Tệp đã sửa:
  - Mới (chép từ `lane/b` rồi sửa): `DeviceGateway.Abstractions` (7 tệp), `DeviceGateway.Core` (8 tệp), `Drivers.Adam` (3 tệp), `Tools/DeviceProbe` (2 tệp),
    `DeviceGateway.Tests` (7 tệp cũ + `DependencyRulesTests.cs` mới). Tất cả `net10.0`, CRLF.
  - Đổi `ConnectionId` `long` → `Guid`: `DeviceGatewayEvent` + 5 loại con, `ConnectionDefinition`, engine (từ điển worker / trạng thái / số thứ tự,
    `ActiveConnectionIds`, `ExecuteAsync`), `ConnectionWorker`; DeviceProbe dùng `Guid.NewGuid()` in ra lúc bắt đầu; test dùng `Guid` cố định.
  - DeviceProbe: bỏ `--compare`, bộ nạp `Advantech.*`, tham chiếu `Drivers.Legacy`; `--info` in model driver mới. Chú thích driver bỏ nhắc `--compare`.
  - Test mới: `Two_connections_keep_separate_state_sequence_and_commands` (2 kết nối Guid: số thứ tự riêng, đọc nền riêng, lệnh tới đúng thiết bị);
    `DependencyRulesTests` (5: không tham chiếu Core / Infrastructure / Server / EF / Npgsql / ASP.NET / WinForms / WPF; driver không tham chiếu Core;
    Abstractions không tham chiếu project nào). Test csproj thêm `Microsoft.NET.Test.Sdk` / xunit như các project test hiện có.
  - `CmsAlarmNext.sln`: thêm 5 project, thư mục giải pháp `src/DeviceGateway`, `src/Tools`, `tests`.
  - `Directory.Packages.props`: thêm `Microsoft.Extensions.TimeProvider.Testing` 10.11.0 và `Microsoft.Extensions.Logging.Abstractions` **10.0.14**
    (**lệch phiếu** — phiếu ghi 10.0.12: EF Core 10.0.14 trong repo kéo theo Logging.Abstractions 10.0.14, khai 10.0.12 sẽ thành hạ version NU1605 —
    lỗi do `TreatWarningsAsErrors` — khi DG-02 cho Server tham chiếu cả hai).
  - `docs/adr/0007`: `ConnectionId` là `Guid` = `devices.id`; ghi hiện trạng (chưa có OpenAPI / `IDeviceCommandSender` / phía Server).
- Đã kiểm / kết quả:
  - `dotnet build CmsAlarmNext.sln`: 0 warning, 0 error.
  - `dotnet test CmsAlarmNext.sln`: xanh — DeviceGateway 59, Core 517, Infrastructure 264, MapView 78, Server.Ui 633.
  - `dotnet test tests\CmsAlarmNext.DeviceGateway.Tests` lặp 3 lần: 59/59 cả 3.
  - Thử làm hỏng: thêm tạm tham chiếu `Drivers.Adam` → `DeviceGateway.Core` + dùng một kiểu ⇒ `Driver_does_not_reference_device_gateway_core` đỏ; trả lại ⇒ xanh.
    (Luật kiểm assembly đã biên dịch: tham chiếu project không dùng kiểu nào sẽ không bị bắt — giống gotcha 3 của NetArchTest.)
  - DeviceProbe `--info` chạy, mã thoát 0; `--set-output 0 on --host 127.0.0.1` và `--latency` thiếu `--allow-output` ⇒ từ chối, mã thoát 1, không kết nối.
  - `grep -i "long connectionId"` trong `src/DeviceGateway`, `src/Tools`, test DeviceGateway: rỗng.
  - **Chạy thật 2026-11-26 trên ADAM-6060 192.168.0.168** (chủ dự án cho phép trong phiên). Trước khi chạy: máy dev 192.168.0.100 không có kết nối TCP nào
    tới 192.168.0.168 (`Get-NetTCPConnection`; CMSAlarmWeb và hai tiến trình `CmsAlarmNext.Server` đang chạy nhưng không kết nối ADAM), cổng 502 mở.
    - `--watch --seconds 10`: Connecting → Connected sau 0,33 s; 12 điểm đọc nền (DI0 off, DI1–5 ON, DO0–5 off), không có thay đổi giả; mã kết nối Guid in đúng.
    - `--set-output 0 on`: `Succeeded` (3 ms), đọc lại DO0 off → ON sau 112 ms. `--set-output 0 off`: `Succeeded` (4 ms), đọc nền lần chạy này thấy DO0 = ON
      (ADAM tự giữ), đọc lại ON → off sau 109 ms.
    - `--set-output 9 on`: `Failed` "Kênh DO 9 ngoài dải 0–5", không ghi thiết bị.
    - Sau khi thử: `--watch --seconds 2` thấy DO0–5 đều off.
- Chưa kiểm / lý do:
  - Chưa nối vào Server (DG-02); `--latency` chưa đo (bàn thử chưa nối dây DO→DI — từ G1-B1).
  - Code `Core` / `Drivers.Adam` chuyển nguyên hành vi, chưa từng qua Codex review (G1-B1 / G1-B2 cũ ở trạng thái "Chờ kiểm tra").
- Commit: chưa (chờ chủ dự án yêu cầu).

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
