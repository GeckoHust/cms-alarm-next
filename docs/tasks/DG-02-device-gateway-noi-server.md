# DG-02 — Nối Device Gateway vào Server: cấu hình từ CSDL, trạng thái sống trên trang Thiết bị / Bản đồ — 2026-11-26

Trạng thái: Chờ kiểm tra (chủ dự án chốt C1–C4 theo đề xuất 2026-11-26; chưa chạy thật)
Loại: Tính năng
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-device-gateway.md` (mục 4, 5), `docs/adr/0007-hop-dong-device-gateway.md`, phiếu `DG-01` (Kết quả),
`docs/Kich-ban-nghiep-vu-ban-cu.md` KB-07, KB-08.

## Bối cảnh
DG-01 đưa Device Gateway vào repo nhưng Server chưa dùng: `CmsAlarmNext.Server.csproj` không tham chiếu `DeviceGateway.*`; trạng thái vai trò
Device Gateway (`DemoServerStatusSource`) và các dòng log "DeviceGateway" (`DemoLogFeed.Samples`) là dữ liệu mẫu; ở chế độ CSDL thiết bị luôn
"Chưa rõ" và "Kiểm tra kết nối" trả "Device Gateway chưa chạy".

Giao diện đã sẵn chỗ cho trạng thái sống — không cần sửa trang:
- `IDeviceCatalog.LiveVersion`, `DeviceRecord.State` / `LastReadAt`, `ChannelRecord.Value` / `ChangedAt` (`Server.Ui/Data/Devices.cs`) — trang Thiết bị
  hỏi `LiveVersion` mỗi giây (`DevicesPage.cs:337`).
- Bản đồ đọc cùng danh mục (`Maps/MapDirectories.BuildChannels`): `ChannelRecord.Value` là **mức thô**, NO / NC áp ở `Core/Maps/Model/MapStates`
  (`InputLevel.IsAbnormal`). Device Gateway cũng phát mức thô → không đảo NC ở phía Device Gateway.
- Chế độ CSDL: `DemoDeviceCatalog` (hàm dựng có `IDeviceStore`) nạp `devices` / `device_channels`, `ConfigurationVersion` tăng mỗi lần lưu.

## Cần chốt trước khi làm (đề xuất của Claude)
| # | Câu hỏi | Đề xuất | Lý do |
|---|---|---|---|
| C1 | Chạy Device Gateway khi nào? | **Chỉ chế độ CSDL `cmsnext`** (có `deviceStore`). Không chạy khi `--no-db` / dữ liệu mẫu và khi `--legacy-db` | Thiết bị mẫu có IP thật (vd 192.168.0.168); `--legacy-db` là thiết bị CMS cũ đang kết nối — không cho hai chương trình cùng nối một ADAM |
| C2 | Bật / tắt thế nào? | Tham số `--no-device-gateway` để tắt khi dev (vd CMS cũ đang chạy cùng bàn thử). Chưa có nút trên giao diện | Nút bật / tắt cần quyền + nhật ký thao tác — đợt sau |
| C3 | Hiện trạng thái ở trang nào trước? | **Cả Thiết bị và Bản đồ** | Cả hai đọc cùng `IDeviceCatalog` — làm một chỗ là có cả hai |
| C4 | Nút "Kiểm tra kết nối" trên hộp thiết bị | Đợt này: thiết bị đang có trong Device Gateway ⇒ trả trạng thái thật (Đã kết nối / Mất kết nối / Chưa rõ, không mở socket thứ hai); thiết bị mới chưa lưu ⇒ giữ "Không rõ" | Mở thêm kết nối Modbus thứ hai tới ADAM đang được đọc là rủi ro (giới hạn số kết nối); kiểm tra thiết bị chưa lưu là phiếu riêng |

## Yêu cầu / tiêu chí nghiệm thu (theo đề xuất C1–C4)
1. **Cấu hình từ danh mục** — `DeviceGatewayConfigurationMapper` (hàm thuần): thiết bị chưa xoá → `ConnectionDefinition`
   (`ConnectionId = devices.id`, `Host`, `Port`, `PollInterval = PollIntervalMs`, `Enabled`, `Options`: `model`, `nodeId = UnitId`).
   Mã hiệu `ADAM-6060` → driver `adam60xx`, model `Adam6060`. Mã hiệu không có driver → bỏ qua kết nối đó, log cảnh báo một lần (không chặn kết nối khác).
   Thiết bị xoá mềm / tắt → không kết nối (engine dừng worker).
2. **Nguồn cấu hình** — `CatalogConfigurationSource : IDeviceGatewayConfigurationSource`: chỉ phát sau khi danh mục nạp xong (`IsLoaded`);
   phát bản mới khi `ConfigurationVersion` đổi (kiểm định kỳ ≤ 1 s); `Version` = `ConfigurationVersion`. Sửa tên / ghi chú / kênh không làm kết nối
   khởi động lại (engine so nội dung — DG-01).
3. **Trạng thái sống** — `DeviceLiveStore` (an toàn đa luồng) nhận sự kiện qua `CatalogSignalSink : IDeviceSignalSink`:
   - `ConnectionStatusChange` → `Connected` / `Disconnected`; `Connecting` giữ "Chưa rõ". Không bao giờ hiện "Mất kết nối" khi chưa có `Disconnected`.
   - `PointChange` (DI / DO, kể cả đọc nền) → lưu mức thô theo (thiết bị, loại, chỉ số); `LastReadAt` / `ChangedAt` = `OccurredAt`.
   - `Disconnected` → giá trị kênh hiện "chưa rõ" (null) nhưng **giữ giá trị đã biết**; `Connected` lại → hiện lại giá trị đã biết
     (KB-08: kết nối lại không có đọc nền, kênh không đổi sẽ không có `PointChange`).
   - Kênh có trên thiết bị nhưng chưa thêm vào `device_channels` → giữ trong store, hiện ngay khi người dùng thêm kênh.
   - Sink không chặn, không ném lỗi (ADR 0007): chỉ cập nhật bộ nhớ + tăng phiên bản.
4. **Danh mục ở chế độ CSDL** phủ trạng thái sống từ `DeviceLiveStore` lên `GetDevices()` / `GetChannels()`; `LiveVersion` tăng khi store đổi;
   `GetSummary()` đếm theo trạng thái thật. Chế độ mẫu và `--legacy-db` không đổi hành vi.
5. **Chạy trong Server** — `DeviceGatewayRuntime` (trong `Server/DeviceGateway/`): dựng `DriverRegistry` (đăng ký `adam60xx`), engine, sink, nguồn cấu hình;
   `Start()` sau `DeviceCatalog.StartLoading()`; khi thoát giao diện: huỷ và chờ tối đa 5 s, quá hạn thì log rồi thoát (không treo thoát).
   Lỗi engine không làm sập Server — báo qua `IUiErrorReporter`.
6. **Log** — `ILoggerFactory` chuyển log Device Gateway vào trang Nhật ký (`DemoLogFeed.Write`, nhóm `DeviceGateway`), mức Information trở lên.
   Khi Device Gateway thật chạy, `DemoLogFeed` không phát các dòng mẫu nhóm `DeviceGateway` (tránh lẫn log giả "192.168.0.168" với log thật).
7. **Trạng thái vai trò** — `DemoServerStatusSource`: vai trò Device Gateway = Tắt khi không chạy (C1 / C2), Cảnh báo khi có thiết bị mất kết nối, Tốt khi còn lại.
8. **Kiểm tra kết nối** (C4) — chế độ CSDL: thiết bị đã lưu và đang chạy trong Device Gateway ⇒ kết quả theo trạng thái sống
   (Đã kết nối ⇒ Thành công kèm lần đọc cuối; Mất kết nối ⇒ Thất bại kèm lỗi cuối; còn lại ⇒ Không rõ). Không mở socket mới.
   Chữ hiển thị mới (nếu có) thêm vào `Strings.resx` + `Strings.en-US.resx`.
9. Tham số `--no-device-gateway` (C2): không dựng runtime, vai trò hiện Tắt.

## Được sửa — CHỈ các tệp này
- `src/Server/CmsAlarmNext.Server/DeviceGateway/**` (mới: mapper, nguồn cấu hình, sink, `DeviceLiveStore`, runtime, logger chuyển tiếp)
- `src/Server/CmsAlarmNext.Server/CmsAlarmNext.Server.csproj` — thêm tham chiếu `DeviceGateway.Core`, `Drivers.Adam`
- `src/Server/CmsAlarmNext.Server/Program.cs` — dựng / dừng runtime, tham số `--no-device-gateway`
- `src/Server/CmsAlarmNext.Server/Demo/DemoDeviceCatalog.cs` — phủ trạng thái sống (chế độ CSDL), `TestConnectionAsync` (C4)
- `src/Server/CmsAlarmNext.Server/Demo/DemoEnvironment.cs` — truyền live store / trạng thái vai trò
- `src/Server/CmsAlarmNext.Server/Demo/DemoServerStatusSource.cs`, `Demo/DemoLogFeed.cs` — mục 6, 7
- `src/Server/CmsAlarmNext.Server.Ui/Resources/Strings.resx`, `Strings.en-US.resx` — chỉ khi có chữ mới (mục 8)
- `tests/CmsAlarmNext.Server.Ui.Tests/DeviceGateway/**` (mới); csproj test thêm `Microsoft.Extensions.TimeProvider.Testing` nếu cần
- `docs/Ke-hoach-device-gateway.md` (dòng trạng thái), `docs/tasks/DG-02-device-gateway-noi-server.md` (Kết quả, trạng thái)

## Không được
- Sửa `DeviceGateway.*` (hợp đồng / lõi / driver) — cần sửa thì dừng, ghi vào phiếu.
- Sửa `Core`, `Infrastructure`, lược đồ CSDL / migration; ghi trạng thái sống vào CSDL.
- Đưa sự kiện vào luật cảnh báo / tạo vụ báo động (G1-A4); bật / tắt đầu ra từ giao diện (G1-A5); nút bật / tắt Device Gateway trên giao diện.
- Chạy Device Gateway ở chế độ mẫu hoặc `--legacy-db`.
- Ghi CSDL `cmsnext` (thêm thiết bị thử) hoặc kết nối ADAM thật khi chủ dự án chưa cho phép trong phiên đang làm.
- Commit khi chưa được yêu cầu; push.

## Bẫy liên quan
- **KB-08:** kết nối lại không có đọc nền → nếu xoá giá trị khi `Disconnected` mà không giữ bản đã biết thì kênh "chưa rõ" mãi sau khi có lại kết nối.
- "Chưa rõ" ≠ "Mất kết nối": chỉ `ConnectionState.Disconnected` mới hiện đỏ (`DeviceConnectionState` ghi chú ở `Devices.cs:5`).
- Giao diện hỏi `GetDevices()` / `GetChannels()` / `LiveVersion` trên luồng giao diện mỗi giây → trả từ bộ nhớ, không chờ khoá lâu; sink không giữ khoá
  của danh mục khi engine đang chờ (áp lực ngược).
- `Snapshot` cache trong `DemoDeviceCatalog` (`_deviceSnapshot`, `_channelSnapshot`) phải bị huỷ khi trạng thái sống đổi.
- Hai thiết bị không cùng IP + cổng + unit (luật DB-02) — vẫn có thể hai unit trên cùng IP: mỗi thiết bị một kết nối Modbus riêng (ghi nhận, không xử lý đợt này).
- Gotcha CLAUDE.md số 4: tiến trình `CmsAlarmNext.Server` khác (bản Release, tài khoản khác) có thể đang chạy với cùng CSDL → hai Device Gateway cùng nối
  một ADAM. Trước khi chạy thử thật: kiểm `Get-NetTCPConnection -RemoteAddress <ip>` và hỏi chủ dự án.
- Thoát giao diện không được treo vì worker chờ sink / socket (DG-01 có `StopTimeout`).
- Chữ hiển thị: VI + EN (`LocalizationTests`).

## Tự kiểm
- `dotnet build CmsAlarmNext.sln` 0 warning; `dotnet test CmsAlarmNext.sln` xanh.
- Test mới (driver giả đăng ký vào registry, không mở mạng): mapper (ADAM, mã hiệu lạ, xoá mềm, tắt); nguồn cấu hình phát khi đổi phiên bản, không phát
  trước khi nạp; live store (đọc nền, `Disconnected` → null, `Connected` lại → giá trị cũ, kênh thêm sau có giá trị); đầu–cuối: thiết bị trong danh mục
  → driver giả đổi DI → `GetChannels()` có giá trị mới, `LiveVersion` tăng; `--no-device-gateway` / chế độ mẫu không dựng runtime; thoát trong ≤ 5 s
  khi driver treo.
- `DeviceGateway.Tests` vẫn xanh (luật phụ thuộc không đổi).
- Chạy thật (chỉ khi chủ dự án cho phép, CMS cũ / Server khác không nối cùng ADAM): Server với CSDL `cmsnext` có thiết bị ADAM-6060 192.168.0.168
  (chủ dự án thêm qua giao diện hoặc cho phép Claude thêm) → trang Thiết bị hiện Đã kết nối + giá trị DI / DO; kích DI0 → trang Thiết bị và Bản đồ đổi;
  rút cáp → sau ~10 s "Mất kết nối", cắm lại → Đã kết nối, giá trị đúng; thoát Server sạch.

## Kết quả — người triển khai ghi
- Tệp đã sửa:
  - Mới `Server/DeviceGateway/`: `DeviceGatewayConfigurationMapper` (ADAM-6060 → `adam60xx`, `model`, `unitId` + `nodeId` = UnitId — driver dùng `unitId` cho khung
    Modbus, `nodeId` cho ảnh chụp / lệnh), `CatalogConfigurationSource` (chỉ phát khi danh mục đã nạp, kiểm phiên bản mỗi 1 s, cảnh báo mã hiệu chưa có driver
    một lần), `DeviceLiveStore` (là sink; `Connecting` ⇒ chưa rõ + bỏ giá trị cũ, `Disconnected` ⇒ ẩn giá trị nhưng giữ, `Connected` ⇒ hiện lại),
    `DeviceGatewayRuntime` (dựng engine + registry, `Start`, dừng ≤ 5 s, `GetHealth`, `ExecuteAsync` để dành G1-A5), `UiLogLoggerFactory`.
  - `DemoDeviceCatalog`: `LiveStore` phủ trạng thái lên `GetDevices` / `GetChannels` / `GetSummary`, `LiveVersion` cộng phiên bản kho; `TestConnectionAsync`
    chế độ CSDL theo trạng thái sống (C4).
  - `DemoEnvironment` (tham số `deviceGateway`, chỉ dựng khi có `deviceStore` và không `--legacy-db`; dừng Device Gateway trước các danh mục),
    `DemoLogFeed` (bỏ dòng mẫu nhóm DeviceGateway khi chạy thật), `DemoServerStatusSource` (vai trò thật / Tắt), `Program.cs` (`--no-device-gateway`, `Start`),
    `Server.csproj` (+ `DeviceGateway.Core`, `Drivers.Adam`).
  - Test mới `Server.Ui.Tests/DeviceGateway/DeviceGatewayServerTests.cs` (11). Không cần thêm gói.
  - Không thêm chữ resx: kết quả "Kiểm tra kết nối" là chuỗi chi tiết tiếng Việt do danh mục trả, cùng cách với bản trước (chưa song ngữ — nợ có sẵn từ GD-02).
- Đã kiểm / kết quả:
  - `dotnet build CmsAlarmNext.sln` 0 warning; `dotnet test CmsAlarmNext.sln` xanh: Server.Ui 644 (+11), DeviceGateway 59, Core 517, Infrastructure 264, MapView 78.
  - 11 test DG-02 lặp 3 lần: xanh. Thử làm hỏng: xoá giá trị đã biết khi `Disconnected` ⇒ test KB-08 đỏ; trả lại ⇒ xanh.
  - Tự rà, đã sửa trước khi báo: vai trò Device Gateway đếm "mất kết nối" theo danh mục đã phủ (thiết bị tắt khi đang mất kết nối không còn giữ Cảnh báo).
  - **Chạy thật 2026-11-26** (chủ dự án cho phép): chương trình thử trong scratchpad dùng mã Server — `DatabaseStartup` + `.run/config/dbconfig.json`
    (cùng tệp Server của chủ dự án đang dùng; không in mật khẩu), `EfDeviceStore` **chỉ đọc**, `DemoDeviceCatalog` + `DeviceLiveStore` + mapper + engine + driver ADAM thật.
    Trước khi chạy: không có kết nối TCP nào tới 192.168.0.168; Server của chủ dự án (PID 49684, bản Release cũ) không có Device Gateway.
    - `cmsnext` có 120 thiết bị ADAM-6060: **119 ở 192.168.10.x** (bật, dạng dữ liệu mẫu) + **"RD" 192.168.0.168**. Lần thử chỉ đưa "RD" vào engine
      (lọc trong chương trình thử) — không kết nối dải 192.168.10.x.
    - Mapper: `model=Adam6060, unitId=1, nodeId=1`. Chưa rõ → Đã kết nối sau ≈ 0,6 s; kho trạng thái sống: DI0 off, DI1–5 ON, DO0–5 off (khớp DG-01).
      `GetSummary`: Connected 1, Disconnected 0. Kiểm tra kết nối: lúc đang kết nối = Không rõ, sau đó = Thành công. Dừng engine 7–8 ms, không lỗi.
  - **Sự cố 2026-11-27 — Server đứng sau khi khởi động** (chủ dự án chạy F5 với `cmsnext`, vào trang Thiết bị rồi Luật cảnh báo):
    - Bằng chứng: chạy `--no-device-gateway` ⇒ hết đứng; debugger VS gắn vào tiến trình (`CheckRemoteDebuggerPresent`); đo: mỗi lần kết nối hỏng ném
      6 `SocketException` (qua các tầng async), 120 thiết bị hỏng ⇒ ≈ 2.000 exception trong 10 s đầu. Dưới debugger mỗi exception dừng cả tiến trình
      ⇒ luồng giao diện đứng. Dựng trang với dữ liệu thật đo được nhanh (Thiết bị 80–250 ms, Luật 40–75 ms; phủ trạng thái sống 0,27 ms) ⇒ không phải trang.
    - Nguyên nhân gốc: 119 thiết bị không tồn tại trong `cmsnext` + mọi kết nối bắt đầu dồn trong 0–1 s. Không debugger: 1.000 thiết bị hỏng tốn ≈ 3,5 s CPU / 30 s,
      không treo — nhưng vẫn dồn kết nối lúc khởi động / mạng có lại và tràn log.
    - **Bổ sung B + D (chủ dự án duyệt 2026-11-27, sửa ngoài phạm vi ban đầu: `DeviceGateway.Core`):**
      - B: `ConnectPacer` + `DeviceGatewayOptions.ConnectSpacing` (mặc định 50 ms ⇒ tối đa 20 lần bắt đầu kết nối / giây, cả thử lại). **Khác đề xuất**
        "tối đa 8 kết nối đang thử + rải 50 ms / thiết bị": giới hạn số đang thử làm thiết bị tốt xếp hàng sau thiết bị chết (IP không trả lời giữ socket
        tới hết 5 s ⇒ 8 chỗ chỉ được 1,6 lần thử / giây) — giới hạn tốc độ thì không. Lượt cấp theo thứ tự xin; thời gian chờ lượt không tính vào
        `ConnectTimeout`. Hệ quả: 1.000 thiết bị cần ≈ 50 s cho vòng kết nối đầu.
      - D: chỉ lần hỏng đầu (hoặc mất kết nối sau khi đã có tín hiệu) ghi Cảnh báo; thử lại hỏng tiếp và "thử kết nối lại sau…" ghi Debug
        (giao diện không hiện); `Connecting` / `Disconnected` / `Connected` vẫn ghi Thông tin.
      - Tệp: `Core/ConnectPacer.cs` (mới), `Core/DeviceGatewayOptions.cs`, `Core/ConnectionWorker.cs`, `Core/DeviceGatewayEngine.cs`;
        test `DeviceGateway.Tests/ConnectPacingTests.cs` (4, mới); `DeviceGatewayEngineTests` và `DeviceGatewayServerTests` đặt `ConnectSpacing = 0`.
      - Kiểm: build 0 warning, toàn solution xanh (DeviceGateway 63, Server.Ui 644…); thử làm hỏng (bỏ giãn nhịp / luôn ghi Cảnh báo) ⇒ 2 test đỏ.
        Đo lại (không debugger, cổng đóng trên 127.0.0.1): 1.000 thiết bị 10 s đầu 17.150 → 966 exception, CPU 30 s 3,5 → 1,1 s; 120 thiết bị 2.028 → 966.
      - Sau sửa, đo độ trễ luồng giao diện (gửi `WM_NULL` tới cửa sổ chính mỗi 100 ms, 30–40 s), cùng `cmsnext` 120 thiết bị:
        F5 (có debugger, PID 29824): ở giây ~70–100 khựng 606 / 878 / 1.367 / 1.087 ms; ở giây ~190: 195 / 343 / 212 ms.
        **Ctrl+F5 (không debugger, PID 44200)**, giây 21–61: chậm nhất **8 ms**, 0 lần > 100 ms; không rò socket (cổng 502: 1 Established + vài SynSent),
        26 luồng, 635 handle. ⇒ Đứng chỉ xảy ra **dưới debugger** (exception kết nối hỏng); chạy thật không bị.
      - Khi debug giao diện bằng F5 với `cmsnext`: dùng `--no-device-gateway`, hoặc tắt / xoá 119 thiết bị 192.168.10.x (mục A).
      - Ghi cho G1-A4: mất mạng diện rộng sinh hàng trăm `Disconnected` cùng lúc — nên gộp theo site / đường mạng, không tạo hàng trăm vụ riêng.
- Chưa kiểm / lý do:
  - **"RD" chưa có kênh nào trong `device_channels`** ⇒ trang Thiết bị / Bản đồ chưa có chỗ hiện giá trị; phủ giá trị lên kênh mới kiểm bằng test.
    Thêm kênh = ghi CSDL, chưa được phép.
  - **Server thật chưa chạy với `cmsnext`**: sẽ kết nối cả 119 thiết bị 192.168.10.x (mỗi thiết bị thử lại tới 30 s một lần) — cần chủ dự án quyết
    (tắt / xoá các thiết bị mẫu đó, hoặc chạy với `--no-device-gateway`).
  - Rút cáp / mất kết nối thật, kích DI trên bàn thử khi đang chạy, giao diện xem bằng mắt.
  - `LastReadAt` = lần cuối có **sự kiện** (kết nối / kênh đổi), không phải mỗi chu kỳ đọc — hợp đồng không phát nhịp sống; giao diện hiện chưa hiện cột này.
  - Thiết bị cùng IP khác unit: mỗi thiết bị một kết nối Modbus riêng (đã ghi ở Bẫy).
- Commit: `c3648b7` trên `main`.

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
