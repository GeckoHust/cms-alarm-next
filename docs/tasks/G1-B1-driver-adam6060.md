# G1-B1 — Driver ADAM-6060 Modbus TCP + DeviceProbe chạy thật — 2026-11-20

Trạng thái: Chờ kiểm tra
Loại: Tính năng
Người triển khai: Claude (luồng B, nhánh `lane/b`)
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/adr/0007-hop-dong-device-gateway.md`, phiếu `G1-B2` (bẫy ghi cho G1-B1), driver cũ
`D:\My Projects\Github\silversea_libs\SilverSea.LibX64_2025\SilverSea.IODevice\Adam60xx.cs` (chỉ đọc).

## Bối cảnh
Chủ dự án duyệt 2026-11-20: làm driver ADAM, chạy thật với bàn thử **192.168.0.168**, **được bật DO**.
Driver cũ (`Adam60xx.cs`): `AdamSocket.SetTimeout(1000,1000,1000)`, cổng 502, chu kỳ 300 ms;
DI = `ReadCoilStatus(1, 6)`, DO = `ReadCoilStatus(17, 6)`, ghi = `ForceSingleCoil(17 + kênh)` (thư viện Advantech đánh số từ 1).
Driver mới dùng địa chỉ giao thức (đánh số từ 0): DI coil 0–5, DO coil 16–21, FC01 đọc, FC05 ghi — **phải đối chiếu trên thiết bị thật**
với thư viện Advantech cũ trước khi dựa vào.

## Yêu cầu / tiêu chí nghiệm thu
1. `ModbusTcpClient` tự viết (không thêm gói): FC01, FC05; khung MBAP đúng; kiểm transaction id / function / mã lỗi Modbus;
   thời gian chờ mỗi yêu cầu (mặc định 1 s); tuần tự hoá yêu cầu (vòng đọc và lệnh dùng chung socket).
2. `Adam60xxDriver : IDeviceDriver` khoá `adam60xx`: model / node lấy từ `ConnectionSettings.Options` (`model` mặc định `Adam6060`,
   `nodeId` mặc định 1); model chưa hỗ trợ → lỗi rõ ràng khi kết nối. Đọc DI + DO mỗi chu kỳ → `PointSnapshot`.
   Lệnh `SetOutputCommand`: thiết bị trả mã lỗi Modbus → `Failed`; hết giờ / lỗi mạng → `Unknown`; kênh ngoài dải → `Failed`.
3. `DeviceProbe`:
   - `--compare --host <ip>`: đọc một lần bằng thư viện Advantech cũ, đóng, rồi đọc bằng driver mới; in từng kênh; khác nhau → mã thoát 2.
   - `--watch --host <ip> [--seconds N]`: chạy `DeviceGatewayEngine` + driver mới, in sự kiện (kết nối, đọc nền, thay đổi).
   - `--set-output <kênh> <on|off> --host <ip> --allow-output`: gửi lệnh qua engine, in kết quả và trạng thái đọc lại.
   - `--latency --host <ip> --allow-output [--do 0] [--di 0] [--count 10]`: đảo DO, đo thời gian tới khi DI đổi (cần nối dây DO→DI).
   - Thiếu `--allow-output` thì không lệnh nào ghi thiết bị.
4. Test với Modbus TCP server giả trên loopback (không cần thiết bị): khung đúng địa chỉ, ghi coil, mã lỗi → Failed, treo → Unknown.
5. Chạy thật trên 192.168.0.168: `--compare` khớp; `--watch` thấy đọc nền; `--set-output` bật/tắt một DO đọc lại đúng; ghi số liệu.

## Được sửa — CHỈ các tệp này
- `src/DeviceGateway/CmsAlarmNext.DeviceGateway.Drivers.Adam/**`
- `src/DeviceGateway/CmsAlarmNext.DeviceGateway.Drivers.Legacy/**` (thêm bộ đọc ADAM bằng thư viện Advantech cũ để đối chiếu)
- `src/Tools/CmsAlarmNext.DeviceProbe/**`
- `tests/CmsAlarmNext.DeviceGateway.Tests/**` (thêm test; csproj thêm tham chiếu project Drivers.Adam)
- `docs/tasks/G1-B1-driver-adam6060.md` — chỉ ghi Kết quả và trạng thái.

## Không được
- Thêm gói NuGet; sửa `Abstractions`, `DeviceGateway.Core`, Server.
- Chạy với thiết bị khi CMS cũ / tiện ích Advantech đang kết nối cùng bộ ADAM. Đổi cấu hình mạng máy dev (chủ dự án làm).
- Bật DO ngoài lệnh `--set-output` / `--latency` có `--allow-output`. Commit ngoài `lane/b`, push.

## Bẫy liên quan
- Thư viện Advantech đánh số coil từ 1, giao thức từ 0 → lệch một là đọc nhầm kênh. Chỉ tin sau `--compare` trên thiết bị thật.
- Driver cũ ghi lại lần hai khi lỗi (2022) — driver mới **không** tự ghi lại: kết quả không rõ để Device Gateway đối soát.
- ADAM giới hạn số kết nối Modbus TCP đồng thời; DeviceProbe đóng kết nối thư viện cũ trước khi mở driver mới.
- Hợp đồng `IDeviceDriver.ConnectAsync` chỉ nhận `ConnectionSettings` → model/node đi qua `Options`; G1-A2 / G1-I1 phải điền `Options`.

## Tự kiểm
- `.\build.ps1 -SkipWeb -SkipMobile`; `git diff --stat` chỉ tệp trên; các lệnh DeviceProbe ở mục 3 trên 192.168.0.168.

## Kết quả — người triển khai ghi
- Tệp đã sửa:
  - `Drivers.Adam`: `ModbusTcpClient.cs` (FC01/FC05, MBAP, tuần tự hoá, hết giờ → đóng kết nối), `Adam60xxDriver.cs`
    (`Adam60xxModel`: Adam6060 / Adam6060W, DI 0–5, DO 16–21).
  - `Drivers.Legacy/LegacyAdamReader.cs`: đọc một lần bằng `AdamSocket` như `Adam60xx.RefreshDIO` (chỉ đọc).
  - `DeviceProbe`: `Program.cs` (`--info`, `--compare`, `--watch`, `--set-output`, `--latency`), `ProbeSupport.cs` (tham số, sink console,
    nguồn cấu hình cố định, logger console không thêm gói). Lệch so với lộ trình: dùng tham số dòng lệnh thay `probe.local.json`.
  - Test: `Adam60xxDriverTests.cs` (10, gồm 1 test engine + driver thật trên server giả), `Fakes/FakeModbusServer.cs`; csproj test thêm tham chiếu `Drivers.Adam`.
- Đã kiểm / kết quả:
  - `.uild.ps1 -SkipWeb -SkipMobile` xanh: 0 warning, test 81/81 (DeviceGateway 53).
  - `DeviceProbe --info` chạy; `--set-output` thiếu `--allow-output` → từ chối, mã thoát 1.
  - **Chạy thật 2026-11-20 trên ADAM-6060 192.168.0.168** (máy dev 192.168.0.100; lúc chạy không có kết nối TCP nào khác tới ADAM —
    `AdamNET.exe` đang mở nhưng không kết nối):
    - `--compare` lúc DO đều off: khớp 12/12 kênh (DI0–5 đều ON, DO0–5 off).
    - `--watch 5 s`: Connecting → Connected sau ≈ 0,2–1 s (gồm trễ khởi động ngẫu nhiên), 12 điểm đọc nền, không có thay đổi giả.
    - `--set-output 0 on`: `Succeeded` (3 ms), đọc lại DO0 = ON sau 111 ms. `--compare` khi chỉ DO0 ON: thư viện cũ và driver mới
      cùng thấy **chỉ DO0** ON → **địa chỉ DO 16–21 đã xác nhận** (lệch một kênh sẽ lộ ra).
    - `--set-output 0 off`: `Succeeded`, đọc lại off sau 111 ms. DO0 giữ trạng thái sau khi probe ngắt kết nối (ADAM tự giữ).
    - `--set-output 9 on`: `Failed` "Kênh DO 9 ngoài dải", không ghi thiết bị.
    - `--compare` sau khi chủ dự án kích DI0 về off: cả hai cùng thấy **chỉ DI0** off → **địa chỉ DI 0–5 đã xác nhận**.
    - `--latency --do 0 --di 0`: DI0 không đổi trong 3 s sau khi bật DO0 → chưa nối dây DO0→DI0; probe đã trả DO0 về off (`Succeeded`).
  - Bổ sung khi chạy: thư viện Advantech cũ cần `Advantech.Protocol.dll` (8.2.12.0) — **chưa có trong `lib/silversea/`**. Đã thêm bộ nạp
    `Advantech.*` cạnh exe trong `DeviceProbe/Program.cs`; lần chạy này chép tay DLL từ `cms_alarm_x64\CMS\bin\x64\Release\` vào thư mục bin
    (không đưa vào repo).
- Chưa kiểm / lý do:
  - `--latency`: chưa đo — bàn thử chưa nối dây DO→DI.
  - Rút cáp / mất mạng thật, chế độ chốt (latch) đầu vào, chạy dài (G1-B3).
  - Đề xuất (cần chủ dự án duyệt — quy tắc không thêm/thay DLL khi chưa hỏi): thêm `Advantech.Protocol.dll` vào `lib/silversea/` + tham chiếu trong
    `Drivers.Legacy.csproj` để `--compare` chạy không cần chép tay.
- Commit: `a113db8` (driver + DeviceProbe), `17e9951` (chạy thật, nạp DLL Advantech) trên `lane/b`.

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
