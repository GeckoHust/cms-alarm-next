# Kế hoạch — Giao diện Server (bản mẫu, dữ liệu mẫu) theo kiểu VMS.Server

> Ngày: 2026-11-21 · Người lập: Claude · Trạng thái: **chờ chủ dự án duyệt — gửi Codex review vòng 1**
> Chủ dự án chốt (2026-11-21): (1) làm **bản mẫu đủ màn hình với dữ liệu mẫu** trước — chưa có host / Windows Service / CSDL;
> (2) giao diện **giống VMS: ReaLTaiizor Material tối**; (3) đăng nhập **như VMS**; (4) **Claude không commit** — chủ dự án tự xem và commit;
> (5) quản lý thiết bị **kiểu danh sách hiện đại**: **bỏ Line** (mỗi Line hiện chỉ có một thiết bị), **không thêm thiết bị qua cây**,
> nhập / thêm / sửa / xoá thiết bị dễ dàng (mục 5);
> (6) giao diện Server có **đủ tính năng bản đồ** (xem + sửa) và **ARM / DISARM** được (mục 6, 7) — bản đồ có ở cả Server và WPF;
> (7) **bỏ Thẻ và đầu đọc thẻ** — gồm cả ARM / DISARM bằng quẹt thẻ (KB-21…24);
> (8) **Khách hàng, địa điểm, khu vực, vùng nằm trong mục Hệ thống** (tab con), không còn mục menu riêng —
> *đã thay (2026-12-05): các mục này nay quản lý theo Site (`Ke-hoach-quan-ly-site.md`); trang Hệ thống theo `Ke-hoach-he-thong.md`*;
> (9) **bỏ Tích hợp** — MQTT ra hệ thống ngoài, BDTT (SignalR), REST tương thích bản cũ, Bảng LED;
> (10) bổ sung theo đối chiếu các hãng: loại vùng, ARM toàn phần / chu vi, thường / cưỡng bức, bỏ qua có thời hạn, tách sự cố,
> giám sát giờ đóng / mở, chế độ thử khu vực, khu vực là đa giác trên bản đồ (mục 6, 7).
> Phác thảo MainForm đã gửi chủ dự án 2026-11-21 (mục 4.1). Menu 10 mục lấy từ khảo sát CMS cũ `cms_alarm_x64` (mục 4.2).
> Liên quan: `Ke-hoach-server-hai-che-do.md` (khung hai chế độ — làm sau, chủ dự án đang chỉnh);
> review `reviews/2026-11-21-ke-hoach-truoc-trien-khai/claude-review-v1.md` (M1, S1).

## 1. Mục tiêu và tiêu chí nghiệm thu

- Mở được cửa sổ Server (F5 trong Visual Studio 2026 hoặc `dotnet run`) với đủ màn hình chính, dữ liệu mẫu, đổi VI/EN lúc chạy,
  đăng nhập quản trị như VMS, ARM / DISARM khu vực và bản đồ chạy với dữ liệu mẫu — để chủ dự án xem bố cục, góp ý **trước** khi viết lõi.
- Form không chứa logic nghiệp vụ, chỉ đọc / ghi qua interface (`I…Source`, `I…Catalog`, `I…Service`) → khi có lõi thật chỉ thay phần
  cài đặt interface, không vẽ lại form.
- Bản mẫu **không** mở socket, không kết nối ADAM / CSDL / SMS / Email / Zalo / MQTT / máy chủ bản đồ, không ghi `%ProgramData%`.
- Nghiệm thu: chủ dự án xem từng đợt (F5) và duyệt bố cục; build + test xanh.

## 2. Tham khảo VMS.Server (đã đọc `D:\My Projects\VMSPro\VMSServer`)

| VMS.Server | Dùng lại thế nào |
|---|---|
| `MainForm : MaterialForm`, theme tối (BlueGrey800 / 900 / 500, nhấn LightBlue200, chữ trắng), `MaterialDrawer` gắn `MaterialTabControl` | Giữ nguyên cách và bảng màu. Cấu hình drawer trong `Load`, không trong ctor (VMS: vẽ trước khi có HWND → lỗi GDI+) |
| Icon menu vẽ bằng FontAwesome.Sharp vào `ImageList` 32-bit | Giữ |
| Mỗi tab nhúng một form (`TopLevel = false`, `FormBorderStyle.None`, `Dock = Fill`) | Giữ — mỗi màn hình là một form riêng, mở độc lập được trong designer |
| `VmsForm`: bù DPI cho DataGridView / NumericUpDown, móc / huỷ sự kiện đổi ngôn ngữ (sự kiện tĩnh giữ form sống) | Lớp nền `PageForm` tương tự. DPI `SystemAware` như VMS; kiểm 100 % và 150 %, lưới không giãn thì mang `DpiLayout` sang |
| `ServerTranslationSource` (ResourceManager + `CultureChanged`), mỗi form có `ApplyLocalization()` | Giữ; chữ trong `Resources/Strings.resx` (vi) + `Strings.en-US.resx` (như Desktop cũ) |
| Đầu cửa sổ: đồng hồ, trạng thái đăng nhập (bấm / Ctrl+L), nút ngôn ngữ | Giữ |
| `AdminAuthHelper.RequireAdminAuth`, `InactivityMonitor` (`GetLastInputInfo`, kiểm mỗi 30 s, mặc định 30 phút) | Giữ ý; tách luật thuần (phiên, hết giờ) ra lớp không phụ thuộc WinForms để test |
| Khay: Hiện / Giới thiệu / Thoát; X → ẩn xuống khay | Giữ; Thoát cần đăng nhập quản trị + hỏi xác nhận |
| `frmDanhSachCamera` + `CameraExcelHelper` (ClosedXML; tiêu đề cột VI/EN; kết quả từng dòng) | Mẫu cho nhập / xuất Excel thiết bị — **thêm bước xem trước và áp dụng nguyên khối** (VMS lưu ngay từng dòng, lỗi giữa chừng thì đã lưu một phần) |

Không mang sang: `ServerHost` / `StaticPool` tĩnh, form tự truy vấn CSDL, log4net.

Bản đồ của CMS cũ (đã đọc `cms_alarm_x64/CMS/Device Properties`): `MapControl` (ảnh nền, biểu tượng vùng / camera kéo đặt, nhấp nháy),
`MapControl.Fence` (hàng rào gắn đầu vào, độ dày, màu trạng thái), `GoogleMapProperty` (GMap.NET, ảnh Google) — làm mới ở mục 7.

## 3. Cấu trúc

```
global.json                               SDK 10.0.401, rollForward latestPatch
Directory.Build.props                     Version 0.0.1, Nullable, TreatWarningsAsErrors, AnalysisLevel 10.0, x64
Directory.Packages.props                  version gói tập trung
CmsAlarmNext.sln
src/Server/CmsAlarmNext.Server.Ui/        thư viện WinForms (net10.0-windows): MainForm, các trang, hộp thoại, chữ VI/EN, interface dữ liệu
src/Server/CmsAlarmNext.Server/           exe (WinExe): Program.Main [STAThread] → MainForm với dữ liệu mẫu (thư mục Demo/)
src/Shared/CmsAlarmNext.MapView/          bộ vẽ bản đồ dùng chung WinForms + WPF (SkiaSharp) — tạo ở GD-05, sau spike GD-01 (mục 7.3)
tests/CmsAlarmNext.Server.Ui.Tests/       xUnit
```

- **Tách Ui khỏi exe** (khác VMS — VMS để chung một project). Lợi: lõi Server sau này (Web SDK, Core, Infrastructure) không dính WinForms
  mà không cần luật riêng; designer VS mở form trong project WinForms thuần ổn định hơn trong project Web SDK; test Ui không kéo cả Server.
  Đánh đổi: thêm một project.
- `CmsAlarmNext.Server.Ui` chỉ biết interface của nó (`Data/I…`) và model hiển thị (record). Khi có lõi: exe cài đặt các interface
  bằng UseCase trong tiến trình (đúng quyết định "giao diện Server và API dùng chung UseCase").
- **Luật nghiệp vụ không nằm ở Ui** (mã trùng, IP / cổng hợp lệ, thiết bị đang gắn vùng / luật khi xoá, khu vực sẵn sàng ARM…): Ui chỉ đọc
  tệp và hiển thị; kiểm tra + áp dụng qua interface (vd `IDeviceCatalog.PreviewImportAsync` / `ApplyImportAsync`,
  `IArmingService.PreviewArmAsync` / `ArmAsync`). Bản mẫu cài trong `Demo/` bằng bộ nhớ; bản thật là UseCase trong Core — WPF và API
  dùng lại đúng luật đó.
- Exe đợt này là WinForms thuần (`Microsoft.NET.Sdk`, `WinExe`); khi làm khung hai chế độ mới đổi sang Web SDK + host (kế hoạch riêng).
- Dữ liệu mẫu ở `src/Server/CmsAlarmNext.Server/Demo/`, chạy trong bộ nhớ, tự đổi trạng thái giả (kênh DI đổi, thiết bị mất / có kết nối,
  báo động mới, dòng log mới) để xem màn hình "sống". Khi dùng nguồn mẫu, cửa sổ luôn hiện nhãn **"Dữ liệu mẫu"**. Nút "Kiểm tra kết nối",
  "Điều khiển DO", "Gửi thử", ARM / DISARM ở bản mẫu chỉ đổi dữ liệu giả.
- Tài khoản mẫu để thử đăng nhập ghi trong `Demo/README.md`. Bộ xác thực mẫu chỉ nằm trong `Demo/` — **phải gỡ / thay trước khi phát hành**
  (ghi vào kế hoạch khung hai chế độ).
- Ngôn ngữ đã chọn lưu theo người dùng Windows ở `%LocalAppData%\CMSAlarmNext\server-ui.json` (sở thích giao diện, không phải dữ liệu máy).
- Gói mới: `ReaLTaiizor` 3.8.2.1, `FontAwesome.Sharp` 6.6.0 (GD-01), `ClosedXML` 0.105.1 (GD-02) — cùng version VMS đang chạy trên .NET 10;
  bộ vẽ bản đồ (`SkiaSharp.Views.WindowsForms`, có thể `Mapsui`) — chốt version sau spike, bản đã phát hành ≥ 2 tuần, ghi version chính xác.
  Test: `Microsoft.NET.Test.Sdk` 17.14.1, `xunit` 2.9.3, `xunit.runner.visualstudio` 3.1.4 (như repo cũ).

## 4. Cửa sổ chính và menu

### 4.1 Bố cục MainForm (phác thảo đã gửi chủ dự án)

```
┌───────────────────────────────────────────────────────────────────────────────────────────┐
│ CMS Alarm Next Server 0.0.1                                                     _  □  ✕   │  thanh tiêu đề MaterialForm
├───────────────────────────────────────────────────────────────────────────────────────────┤
│ [Dữ liệu mẫu]  ● ARM 14/20 khu vực [ARM] [DISARM]   21-11-2026 14:24  Chưa đăng nhập  VI │  dải trạng thái
├──────────────────────┬────────────────────────────────────────────────────────────────────┤
│ Tổng quan            │  ┌ Máy chủ ─────────────────┐  ┌ Tài nguyên ──────────────────┐   │
│ Bản đồ, giám sát     │  │ tên, HĐH, CPU / RAM, IP  │  │ CPU %, RAM %, thời gian chạy │   │
│ Thiết bị             │  └──────────────────────────┘  └──────────────────────────────┘   │
│ Luật báo động        │  ┌ Vai trò ─────────────────┐  ┌ Thiết bị ────────────────────┐   │
│ Camera               │  │ 6 vai trò: chạy/tắt/lỗi  │  │ tổng, đang kết nối, mất, tắt │   │
│ Thông báo            │  └──────────────────────────┘  └──────────────────────────────┘   │
│ Người dùng           │  ┌ Báo động ────────────────┐  ┌ CSDL, máy trạm ──────────────┐   │
│ Hệ thống             │  │ đang mở, chưa nhận, ARM  │  │ PostgreSQL, số WPF / web     │   │
│ Bản quyền            │  └──────────────────────────┘  └──────────────────────────────┘   │
│ Nhật ký              │  ┌ Sự cố ───────────────────┐  ┌ Vùng đang bỏ qua ────────────┐   │
│                      │  │ mất kết nối, kỹ thuật    │  │ số vùng, sắp hết hạn         │   │
│                      │  └──────────────────────────┘  └──────────────────────────────┘   │
├──────────────────────┴────────────────────────────────────────────────────────────────────┤
│ ● Server đang chạy   http://0.0.0.0:5080   Chế độ: giao diện           X = ẩn xuống khay  │  thanh trạng thái
└───────────────────────────────────────────────────────────────────────────────────────────┘
```

- Dải trạng thái: nhãn "Dữ liệu mẫu" (chỉ khi dùng nguồn mẫu); **ô trạng thái ARM** (số khu vực đang ARM / tổng trong phạm vi người dùng,
  màu theo trạng thái) + nút **ARM** / **DISARM** (mục 6); số **sự cố** chưa xác nhận (mục 6.4); đồng hồ; trạng thái đăng nhập (bấm / Ctrl+L); ngôn ngữ (bấm để đổi VI/EN lúc chạy).
- Menu bên trái thu gọn được thành chỉ còn icon (như VMS). Bấm thẻ ở Tổng quan → sang trang tương ứng.
- Tổng quan 8 thẻ: Máy chủ, Tài nguyên, Vai trò, Thiết bị, Báo động, CSDL / máy trạm, **Sự cố** (6.4), **Vùng đang bỏ qua** (6.3).
- Khay: Hiện / Giới thiệu / Thoát. X → ẩn xuống khay (lần đầu hiện bong bóng "Server vẫn chạy").
  Thoát → cần đăng nhập → hỏi "Dừng Server sẽ ngừng xử lý báo động. Tiếp tục?".
- Mục của vai trò tuỳ chọn đang tắt (vd Camera khi tắt vai trò Media) vẫn hiện nhưng mờ + ghi chú lý do; tô màu riêng, không dùng `Enabled = false`
  (bài học CMS cũ: chữ nút bị tắt gần như không thấy trên nền tối).

### 4.2 Menu 10 mục (một cấp như VMS; chi tiết là tab con trong trang)

Thứ tự: theo dõi trước (Tổng quan, Bản đồ), sau đó theo trình tự dựng một công trình: thiết bị → luật → thông báo; khách hàng / địa điểm / khu vực / vùng nằm trong Hệ thống (chủ dự án chốt 2026-11-21).

| # | Mục | Tab con / nội dung | Lấy từ CMS cũ | Thao tác cần đăng nhập |
|---|---|---|---|---|
| 1 | Tổng quan | 8 thẻ ở mục 4.1 | Thanh trạng thái, "Trạng thái cảnh báo" | — |
| 2 | Bản đồ, giám sát | Bản đồ (xem / sửa) + danh sách khu vực có ARM / DISARM (mục 6, 7) | `MapControl`, `MapControl.Fence`, `GoogleMapProperty`, nút ARM/DISARM đầu cửa sổ | ARM / DISARM, sửa bản đồ |
| 3 | Thiết bị | Thiết bị · Kênh (mục 5) | Cấu hình hệ thống (Line / Thiết bị / I/O), `frmSearchDevice` | Thêm / sửa / xoá / bật-tắt / nhập |
| 4 | Luật báo động | Luật theo đầu vào (ưu tiên, thời gian tác động tối thiểu, thời gian tối thiểu giữa hai lần báo, khung giờ hiệu lực, giữ đến khi hết tín hiệu, hành động: nhấp nháy bản đồ, âm thanh, email / SMS / Zalo, bật output, PTZ, chụp ảnh ≤ 4 camera; sao chép sang đầu vào khác) · Lịch ARM / DISARM theo khu vực (cũng là lịch hoạt động cho giám sát giờ đóng / mở, mục 6.5) · Còi, đèn (tự tắt sau N giây, lịch tắt còi) | `AlarmProperty`, `frmCopyAlarmTo`, tab Thiết lập chung | Sửa |
| 5 | Camera | Camera · Máy chủ VMS Pro · VMS Core — **kế hoạch riêng `Ke-hoach-camera.md`** (2026-11-24: VMS Pro là một loại camera, chọn kênh từ danh sách) | Camera, `frmVmsProImport` | Sửa |
| 6 | Thông báo | Email (SMTP / Office 365) · SMS (modem GSM, khung giờ, ARM/DISARM bằng tin nhắn) · Zalo OA · **Danh bạ người nhận** (mới — luật chọn người nhận, không gõ lại số ở từng đầu vào như bản cũ) | Tab Email & SMS, tab Zalo | Sửa, Gửi thử |
| 7 | Người dùng | Người dùng · Vai trò, phạm vi theo khách hàng / địa điểm (cũ chỉ 2 cấp) · Máy trạm đang kết nối (mới) | Quản trị người sử dụng | Mọi thao tác ghi |
| 8 | Hệ thống | *Đã thay (2026-12-05) bằng `Ke-hoach-he-thong.md`: Đơn vị sử dụng · Bảo mật · Cơ sở dữ liệu · Dọn dữ liệu (sau); khách hàng → vùng quản lý theo Site. Mô tả cũ giữ để đối chiếu:* Đơn vị sử dụng · **Khách hàng · Địa điểm · Khu vực · Vùng** (mỗi tab là danh sách có tìm / lọc + khung sửa bên phải + nhập / xuất Excel, cùng kiểu trang Thiết bị, không dùng cây để thêm; vùng có loại vùng + nhãn chu vi / bên trong — mục 6.1; khu vực có trễ vào / trễ ra, lịch hoạt động, chế độ thử — mục 6) · Mạng, cổng (vai trò bật / tắt) · CSDL, sao lưu (tự động, sao lưu ngay, khôi phục) · Dọn dữ liệu (giữ N ngày, ngưỡng ổ đĩa, kèm ảnh / video) · Phiên đăng nhập (tự đăng xuất) | Trạm (Station), tab Đơn vị sử dụng, Cơ sở dữ liệu, Dọn dẹp dữ liệu | Thêm / sửa / xoá; khôi phục CSDL xác nhận hai bước |
| 9 | Bản quyền | Thông tin license (số thiết bị / kênh, hạn dùng) · Nhập license | Đăng ký | Nhập |
| 10 | Nhật ký | Log chương trình trực tiếp (lọc mức, tìm, tạm dừng cuộn) · **Nhật ký thao tác** (ai đổi gì, lúc nào — theo `LogType` cũ: đăng nhập, đổi cấu hình, ARM / DISARM, tắt báo động / bật output thủ công…) · Xuất gói hỗ trợ (D8) | Nhật ký chương trình | Xuất gói |

**Đăng nhập (như VMS):** xem không cần đăng nhập; mỗi thao tác ghi gọi `AdminGate.Require(tên thao tác)` → chưa đăng nhập thì hiện hộp
đăng nhập; xác thực lỗi hoặc không rõ → từ chối (fail-closed). Tự đăng xuất sau N phút không thao tác (mặc định 30). Đây chỉ là lớp ngoài:
khi có lõi thật, quyền phải kiểm lại trong UseCase (review S1).

**Chưa đặt ở giao diện Server — thuộc WPF (máy trạm trực ban):** Video Wall, camera bật theo báo động, điều khiển output thủ công
(`frmDeviceControl`), màn hình RISCO, báo cáo sự kiện / thống kê, tuỳ chọn màn hình, đổi mật khẩu của chính mình.
Hàng đợi báo động + xử lý sự kiện (`frmEventSolution`) và tạm dừng đầu vào (`frmModeActiveInputAlarm`): **chờ Q-UI8** — đề xuất đưa cả vào
giao diện Server (dùng chung UseCase với WPF) vì bản đồ nhấp nháy + ARM ở đây thì người trực sẽ xử lý báo động ngay tại máy chủ.

**Bỏ (kiến trúc mới thay thế):** chế độ Server/Client qua MQTT 1883 (→ Client Gateway); `DatabaseConfig.exe` và đường SQL Server
(→ PostgreSQL, bộ cài + tab CSDL); khởi động cùng Windows, tự khởi động lại lúc HH:mm, tự đăng nhập, thu nhỏ khi khởi động
(→ Windows Service + recovery).

**Bỏ theo quyết định chủ dự án (2026-11-21):** thẻ và đầu đọc thẻ — quản lý thẻ, đầu đọc, ARM / DISARM bằng quẹt thẻ
(KB-21…24; `Du Lieu/frmCard*`, `frmReader*`, tab Đầu đọc thẻ, cây "Readers" của bản cũ).

**Bỏ theo quyết định chủ dự án (2026-11-21):** tích hợp ra ngoài — MQTT ra broker ngoài (KB-36), BDTT qua SignalR (KB-34),
REST tương thích bản cũ cổng 6001 (`RESTServer`, KB-25, KB-57), Bảng LED (`frmLedBoard`, `frmLedDevice`, KB-60).
WPF / web / app vẫn đi qua API của Client Gateway (không phải REST cũ).

## 5. Trang Thiết bị (danh sách phẳng, bỏ Line)

### 5.1 Mô hình

> **Cập nhật 2026-11-22 (GD-02e, chủ dự án chốt "Bỏ hẳn Mã"):** thiết bị **không còn mã**; nhận diện bằng **IP + cổng + Unit ID** (như CMS cũ:
> Line = IP). "Loại" (hồ sơ) đổi tên thành **Mã hiệu**; thêm **Chủng loại** = "Loại thiết bị" của Line ở CMS cũ (ADAM60XX…), suy ra từ mã hiệu.
> Nhập Excel khớp dòng theo địa chỉ (thay Q-UI1), sheet Kênh ghi thiết bị bằng IP / cổng / unit; thêm hàng loạt bỏ mẫu mã; nhân bản chỉ tăng IP.
> Chi tiết: `docs/tasks/GD-02e-bo-ma-chung-loai-ma-hieu.md`. Các dòng nhắc "mã" bên dưới là thiết kế cũ.

- **Bỏ Line.** Thiết bị tự mang địa chỉ: hồ sơ (vd ADAM-6060), **mã** (duy nhất, người dùng đặt, vd `KHO1-02`), tên, IP + cổng
  (hoặc cổng COM + tốc độ), unit / node, địa điểm, khu vực, bật / tắt, ghi chú.
- Kênh vào / ra **tự sinh theo hồ sơ** (ADAM-6060: 6 DI + 6 DO, bảng địa chỉ đã kiểm trên thiết bị thật) — bỏ "Thêm Input/Output" và
  "Tự động đồng bộ Input/Output" của bản cũ.
  **Thay bởi GD-02c (chủ dự án chốt 2026-11-21):** thiết bị mới chưa có kênh; người dùng thêm / xoá hẳn kênh ở tab Kênh, số kênh đếm từ 0 và
  giới hạn theo hồ sơ (ADAM-6060: 0–5) — xem `docs/tasks/GD-02c-kenh-them-xoa-loc-thiet-bi.md`.
- Bên trong Device Gateway vẫn có một kết nối cho mỗi thiết bị (`ConnectionDefinition` một `NodeDefinition`, ADR 0007 giữ nguyên).
  Thiết bị RS-485 dùng chung cổng COM (ADAM-4000…) về sau: Server tự gom các thiết bị cùng cổng vào một kết nối — người dùng vẫn
  thêm từng thiết bị, không thấy Line.

### 5.2 Thao tác

> **Cập nhật 2026-11-21:** cột danh sách, form thêm / sửa và hộp xoá đã đổi theo chủ dự án — xem mục 5.3 (thay các dòng tương ứng bên dưới).

| Việc | Cách làm |
|---|---|
| Danh sách | Mỗi thiết bị một dòng: chấm trạng thái (đang kết nối / mất kết nối / tắt), mã, tên, địa chỉ, hồ sơ, địa điểm, khu vực, lần đọc cuối. Tìm (tên, mã, IP), lọc (địa điểm, loại, trạng thái), sắp xếp, chọn cột. Lưới chế độ ảo (`VirtualMode`) cho hàng nghìn dòng |
| Thêm một | Khung sửa trượt ra bên phải (không hộp thoại). Chọn hồ sơ → tự điền cổng mặc định, số kênh. Nút "Kiểm tra kết nối" (chỉ đọc) |
| Nhân bản | Chép thiết bị đang chọn, IP và mã tự tăng một |
| Thêm hàng loạt | Dải IP (vd .10 – .50) + mẫu tên `KHO-{n}` + mẫu mã + chung hồ sơ, địa điểm; xem trước danh sách trước khi tạo |
| Sửa hàng loạt | Chọn nhiều dòng → đổi địa điểm, khu vực, chu kỳ đọc, bật / tắt cùng lúc |
| Nhập Excel / CSV | Tệp mẫu 2 sheet: **Thiết bị**, **Kênh** (thiết bị, kênh, tên, NO / NC, vùng); tiêu đề cột VI hoặc EN. Bước **Xem trước**: mỗi dòng Thêm mới / Cập nhật / Không đổi / Lỗi + lý do; còn lỗi thì không cho áp dụng. Khớp dòng theo **mã thiết bị**. **Áp dụng nguyên khối** (lưu hết hoặc không lưu gì) + ghi nhật ký thao tác. **Không** có chế độ "xoá thiết bị không có trong tệp" |
| Xuất Excel | Đúng mẫu nhập → sửa hàng loạt trong Excel rồi nhập lại |
| Xoá | Chọn nhiều → hộp xác nhận nêu ảnh hưởng (số kênh đang gắn vùng, số luật, số biểu tượng trên bản đồ) + lựa chọn "Tắt thay vì xoá". Xoá = ẩn, giữ lịch sử (sự kiện cũ vẫn hiện đúng tên thiết bị); bộ lọc "Hiện thiết bị đã xoá" + khôi phục |
| Tab Kênh | Lưới phẳng kênh của mọi thiết bị (thiết bị, kênh, DI/DO, tên, NO/NC, vùng, trạng thái sống); lọc, sửa hàng loạt, đổi tên theo mẫu; chế độ **walk test** tô sáng kênh vừa đổi |
| Phím tắt | Ctrl+N thêm, F2 sửa, Ctrl+D nhân bản, Del xoá, Ctrl+F tìm |

- Phần đọc tệp Excel (tệp → dòng) ở Ui (`DeviceWorkbook`, ClosedXML), có unit test. Kiểm tra + áp dụng qua `IDeviceCatalog` (mục 3).
- Dò thiết bị trên mạng (quét dải IP cổng 502): **chưa làm** — quét mở kết nối tới cả ADAM CMS cũ đang dùng, trái quy tắc
  "không hai phần mềm cùng kết nối một ADAM". Khi làm: chỉ quét dải IP người dùng nhập, có cảnh báo.

### 5.3 Thiết kế lại giao diện (chủ dự án chốt 2026-11-21)

- **Cột danh sách:** STT · Tên thiết bị · Địa chỉ IP · Port · Loại · Địa điểm · Khu vực · Trạng thái (Chu kỳ đọc, Ghi chú ẩn sẵn, bật bằng
  Thêm ▾ → Chọn cột). Bỏ cột Mã, Unit, Lần đọc cuối — Mã vẫn là khoá nhập Excel, có trong form và ô tìm. STT không sắp xếp.
- **Thêm / sửa / nhân bản mở form riêng** (thay khung trượt bên phải; **bản gọn** 2026-11-21: nhãn căn phải cùng dòng với ô nhập, hai cặp trường mỗi hàng, tiêu đề nhóm là dòng chữ nhỏ + đường kẻ, form tự vừa chiều cao, thanh tiêu đề tối): 4 nhóm Thông tin / Kết nối / Vị trí / Khác, tên đứng đầu, IP + Port + Unit
  một hàng, "Kiểm tra kết nối" ngay dưới, trường bắt buộc có `*`, lỗi hiện dưới từng ô, Huỷ / Lưu căn phải (Lưu là nút chính, Enter = Lưu),
  đóng khi còn thay đổi chưa lưu thì hỏi.
- **Thanh lệnh:** một nút chính "+ Thêm thiết bị"; Sửa, Nhân bản; Xoá màu đỏ tách riêng; lệnh ít dùng (thêm / sửa hàng loạt, khôi phục,
  nhập / xuất Excel, chọn cột) trong menu "Thêm ▾"; phím tắt chuyển vào tooltip; ô tìm có chữ gợi ý ở bên phải.
- **Chip trạng thái có số đếm** (Tất cả / Đang kết nối / Mất kết nối / Đã tắt / Chưa rõ — chip Chưa rõ chỉ hiện khi có) thay ô chọn trạng thái;
  chip Mất kết nối viền đỏ khi > 0.
- **Lưới:** trạng thái vẽ chấm màu; thiết bị bình thường chữ nhạt, mất kết nối chữ đỏ + vạch đỏ đầu dòng; menu chuột phải (Sửa, Nhân bản,
  Xoá, Khôi phục, Xem kênh).
- **Khung kênh của thiết bị đang chọn** (dưới lưới, ẩn / hiện được): mỗi kênh một chip "DI1 Cửa chính · Mức 0". Hiện **mức tín hiệu thô**
  (Mức 1 / Mức 0 / Chưa rõ), không suy ra đóng / mở hay báo động — với tiếp điểm khô ADAM mức 0 / 1 ứng với đóng / mở còn phụ thuộc cách đấu,
  và diễn giải báo động là việc của rule engine (G1-A3). Tab Kênh dùng cùng cách hiện.
- **Thanh đáy:** "Đang hiện x / y thiết bị · Đã chọn n". Tab Thiết bị / Kênh dạng chữ gạch chân.
- **Hộp xoá:** câu hỏi "Xoá n thiết bị?", tên thiết bị (5 tên đầu + "và k thiết bị khác"), ảnh hưởng dạng danh sách, nút đỏ "Xoá n thiết bị"
  + "Tắt thay vì xoá" + Huỷ; Enter không xoá.
- **Thêm hàng loạt:** xem trước tự cập nhật khi gõ (bỏ nút Xem trước), giải thích mẫu bằng ví dụ.
- **Giao diện tối đồng bộ:** ô chọn tự vẽ nền tối, ô số tự viết (`IntBox`, thay `NumericUpDown` có nút sáng màu), menu thả nền tối,
  nút chính / phụ / nguy hiểm (`UiTheme.StylePrimary/StyleSecondary/StyleDanger`). Thành phần: `Controls/UiControls.cs`
  (`StatusChip`, `TabHeader`, `IntBox`, `UiMenus`).
- Không đổi luật nghiệp vụ, không đổi `IDeviceCatalog`.

## 6. ARM / DISARM, vùng và khu vực

Bổ sung 2026-11-21 sau khi đối chiếu các hãng (Genetec Security Center, Bosch BIS, Bold Manitou, Ajax PRO Desktop) và tiêu chuẩn
(SIA CP-01, BS 8243, ISA-18.2) — chủ dự án duyệt đưa vào: loại vùng (6.1), chế độ ARM (6.2), bỏ qua có thời hạn (6.3), tách sự cố (6.4),
giám sát giờ đóng / mở (6.5), chế độ thử khu vực (6.6), khu vực là đa giác trên bản đồ (7.1).

**Nơi thao tác:** nút ARM / DISARM ở dải trạng thái → hộp ARM (mục 6.2); danh sách khu vực ở trang Bản đồ, giám sát; bấm / chuột phải
lên đa giác khu vực trên bản đồ.

### 6.1 Loại vùng (tab Vùng trong Hệ thống)

| Loại | Khi khu vực ARM | Khi khu vực DISARM | Ví dụ |
|---|---|---|---|
| Tức thời | Báo động ngay | Không báo | Cửa sổ, hàng rào, cảm biến chu vi |
| Trễ | Lúc ARM: đếm ngược trễ ra; khi kích hoạt: đếm ngược trễ vào, hết giờ chưa DISARM mới báo | Không báo | Cửa ra vào chính |
| Theo sau | Báo ngay, trừ khi đang đếm trễ vào / trễ ra (người đi trên đường vào) | Không báo | Hồng ngoại hành lang sau cửa chính |
| 24 giờ | Báo động ngay | **Vẫn báo** | Nút khẩn cấp, chống phá, két sắt |
| Kỹ thuật | Tạo **sự cố** kỹ thuật (6.4), không phải báo động xâm nhập | Như khi ARM | Ngập nước, nhiệt độ, **cửa mở quá N giây** |
| Chỉ báo | Chỉ ghi sự kiện + âm báo nhẹ ở máy trực | Như khi ARM | Cửa kho mở trong giờ làm việc |

- Thuộc tính thêm của vùng: nhãn **chu vi / bên trong** (cho ARM chu vi, 6.2); số giây cho "cửa mở quá lâu"; được phép bỏ qua hay không
  (vùng 24 giờ: chỉ quyền riêng mới bỏ qua được).
- Thời gian trễ vào / trễ ra đặt theo **khu vực** (đề xuất mặc định 30 s), chỉ áp cho vùng Trễ / Theo sau.

### 6.2 Chế độ ARM

- **Toàn phần**: mọi vùng. **Chu vi**: chỉ vùng nhãn chu vi (+ vùng 24 giờ luôn chạy) — dùng khi người còn ở bên trong
  (như Master / Perimeter của Genetec).
- **ARM thường**: còn vùng mở, thiết bị mất kết nối hoặc kênh lỗi → **không ARM**, hiện danh sách. **ARM cưỡng bức** (quyền riêng):
  tự bỏ qua một lần các vùng đó (6.3) rồi ARM, ghi nhật ký từng vùng; DISARM thì các bỏ qua này tự gỡ (như Normal / Force của Genetec).
- Hộp ARM: chọn khu vực (hoặc "Toàn hệ thống") → Toàn phần / Chu vi → kiểm sẵn sàng → nút **ARM**, hoặc **ARM cưỡng bức** khi có quyền.
- Trạng thái khu vực: Đã DISARM · Đang đếm trễ ra · Đã ARM toàn phần · Đã ARM chu vi · ARM một phần (có vùng bỏ qua) · Đang báo động ·
  Đang thử · Không rõ.

### 6.3 Bỏ qua (tạm dừng) vùng có thời hạn

- Hai kiểu: **một lần** (tự gỡ ở lần DISARM kế tiếp) và **tới giờ** (tự gỡ khi hết hạn; thời hạn tối đa cấu hình được). Không có bỏ qua
  vô thời hạn — vùng muốn ngừng hẳn thì tắt vùng trong cấu hình. Bản cũ "tạm dừng báo động" không có hạn (KB-48).
- Bắt nhập lý do; ghi nhật ký người bỏ qua / người gỡ / tự gỡ.
- Vùng bị bỏ qua vẫn ghi sự kiện, không báo động (giữ nghĩa `IsReadyForAlarm` của bản cũ).
- Tổng quan có thẻ **"Vùng đang bỏ qua"** (số vùng, vùng sắp hết hạn); bấm → danh sách, gỡ được.

### 6.4 Sự cố tách khỏi báo động

- **Sự cố** (màu vàng, danh sách riêng): thiết bị mất kết nối, lỗi cấu hình, vùng Kỹ thuật kích hoạt. Người trực **xác nhận đã biết**;
  sự cố tự đóng khi phục hồi (vẫn giữ trong lịch sử).
- **Báo động** (màu đỏ, hàng đợi báo động): vùng Tức thời / Trễ / Theo sau / 24 giờ kích hoạt theo 6.1.
- Tổng quan có thẻ **Sự cố**; dải trạng thái hiện số sự cố chưa xác nhận.

### 6.5 Giám sát giờ đóng / mở

- Khu vực có **lịch hoạt động** theo ngày trong tuần (giờ mở, giờ đóng) — dùng chung với lịch ARM / DISARM tự động (trang Luật báo động).
- **Chưa ARM đúng giờ**: quá giờ đóng + N phút khu vực vẫn DISARM → sự kiện cần xử lý (như *Late to Close* của Manitou).
- **DISARM ngoài giờ**: DISARM ngoài khung giờ mở → sự kiện cần xử lý; người dùng được phép "mở bất kỳ giờ nào" thì không tạo.

### 6.6 Chế độ thử khu vực

- Đặt khu vực **"Đang thử"** trong N giờ (tự kết thúc): vẫn ghi sự kiện, **không** gửi thông báo, **không** leo thang, còi theo tuỳ chọn;
  hiện rõ trên Tổng quan, bản đồ, dải trạng thái.
- Kết thúc → **báo cáo walk test**: vùng đã kích hoạt / chưa kích hoạt trong lúc thử; xuất Excel / PDF.
- Bắt đầu / kết thúc ghi nhật ký thao tác.

### 6.7 Luật chung ARM / DISARM

| # | Luật | Ghi chú / nguồn |
|---|---|---|
| 1 | **ARM theo khu vực.** "Toàn hệ thống" = thao tác áp cho mọi khu vực trong phạm vi người dùng, không có cờ chung như `SystemArming` cũ. Trạng thái theo 6.2 | KB-11…14 |
| 2 | **Kiểm sẵn sàng trước khi ARM:** ARM thường / ARM cưỡng bức (6.2). Bản cũ không kiểm | KB-11 |
| 3 | **DISARM từ mọi nguồn cùng một xử lý** (giao diện Server, WPF, lịch, SMS, API): nhả còi / output, tắt âm thanh, xoá giữ nhấp nháy hàng rào, gỡ bỏ qua một lần | Bản cũ lệch: KB-13, KB-15, KB-25 |
| 4 | Bắt đăng nhập + quyền theo phạm vi; ARM cưỡng bức, bỏ qua vùng 24 giờ, chế độ thử cần quyền riêng; hộp xác nhận ghi số lượng ("DISARM 20 khu vực?"); không gán phím tắt một phím | KB-12 |
| 5 | **Nhật ký thao tác:** ai, lúc nào, từ đâu ("Server console" / máy trạm / lịch / SMS / API), khu vực nào, chế độ ARM, vùng nào bị bỏ qua | — |
| 6 | Giao diện Server chỉ là **một nơi gọi**: dùng chung UseCase ARM / DISARM với WPF và API (`IArmingService`). Server chạy dạng Windows Service (không cửa sổ) thì vẫn ARM / DISARM từ WPF / web / app | — |
| 7 | Lệnh tới tủ báo động (RISCO, Genio… — GĐ3) có kết quả không rõ → trạng thái "Không rõ", đối soát lại trạng thái thật, không coi là thất bại | KB-26 |
| 8 | ARM / DISARM tay khi khu vực có lịch: theo Q-UI9 (đề xuất: tay có hiệu lực tới mốc lịch kế tiếp, hiện "Thủ công đến 18:00") | KB-16, Q-D1 |
| 9 | Trễ vào / trễ ra theo khu vực, áp cho vùng Trễ / Theo sau (6.1); đang đếm hiện "Đang đếm trễ ra" / "Đang đếm trễ vào" | Chủ dự án chốt 2026-11-21 |

Bản mẫu: `IArmingService` cài trong `Demo/` — một số vùng mẫu luôn "mở" để thử ARM thường / cưỡng bức, một vùng bỏ qua sắp hết hạn,
một khu vực quá giờ đóng chưa ARM; không gửi lệnh ra đâu. Luật mẫu chỉ để xem giao diện, **không phải đặc tả** (mục 11).

## 7. Bản đồ, giám sát

> **Nguồn hiện hành:** `Ke-hoach-ban-do.md` (mặt bằng, MAP-01…06, duyệt 2026-11-25) và `Ke-hoach-ban-do-gis.md` (GIS, duyệt 2026-12-05). Mục này giữ làm lịch sử;
> đã chốt khác: bộ vẽ GDI+ tự viết qua `IMapCanvas` (không SkiaSharp / Mapsui — thay 7.3), Maps thuộc vai trò [1] Directory, dữ liệu theo `Ke-hoach-ban-do.md` (thay 7.2).

### 7.1 Tính năng

| Phần | Bản cũ | Bản mới |
|---|---|---|
| Sơ đồ mặt bằng | Ảnh nền, biểu tượng vùng / camera kéo đặt | Như cũ + phóng to / thu nhỏ / kéo; nhiều bản đồ mỗi địa điểm; **bản đồ lồng nhau** (tòa nhà → tầng: biểu tượng liên kết sang bản đồ con); biểu tượng thiết bị, khu vực |
| Đặt biểu tượng | Từng cái | Khung **"Chưa đặt lên bản đồ"** (vùng / camera / thiết bị của địa điểm chưa có vị trí) → kéo thả, chọn nhiều đặt hàng loạt |
| Hàng rào | Đường gấp khúc theo đầu vào, độ dày, giữ nhấp nháy, màu trạng thái | Giữ nguyên ý (KB-50…52) |
| Khu vực | — (chỉ có ARM chung) | Vẽ **đa giác khu vực**, tô màu theo trạng thái khu vực (6.2); di chuột / bấm để ARM / DISARM, xem vùng đang mở, nhận báo động — như bản đồ của Genetec |
| Bản đồ ngoài trời | GMap.NET + ảnh Google | Nền **ViewPro Map Server** của công ty, vẽ bằng GMap.NET — theo Q-UI11 (ảnh Google không giấy phép là vi phạm điều khoản; nhiều công trình không có internet; không dùng nền trực tuyến) |
| Giám sát | Biểu tượng nhấp nháy, bấm camera xem | Màu trạng thái trực tiếp (bình thường / báo động / mất kết nối / bỏ qua / tắt); báo động → **tự chuyển tới bản đồ có vùng đó** (tắt được); bấm vùng → thông tin + thao tác; bấm camera → xem video (khi có vai trò Media); chuột phải khu vực → ARM / DISARM |
| Sửa | Form riêng (`MapProperty`) | Chế độ **"Sửa bản đồ"** ngay trên bản đồ (cần đăng nhập quản trị): đổi ảnh nền, đặt / di chuyển / xoá biểu tượng, vẽ hàng rào, tạo liên kết bản đồ con; Lưu / Huỷ thay đổi |

Xoá vùng / thiết bị / camera đang có biểu tượng trên bản đồ → hộp xác nhận nêu số biểu tượng bị ảnh hưởng (mục 5.2); biểu tượng mồ côi hiện
cảnh báo trong chế độ Sửa, không lỗi khi xem.

### 7.2 Dữ liệu (đề xuất, chốt ở G1-A2 hoặc phiếu bản đồ)

- `Map`: địa điểm, tên, loại (mặt bằng / ngoài trời), ảnh nền (lưu trong CSDL hoặc thư mục media của Server — chốt sau), bản đồ cha.
- `MapItem`: bản đồ, loại (vùng / thiết bị / camera / khu vực / liên kết bản đồ), đối tượng tham chiếu, vị trí (toạ độ ảnh hoặc kinh / vĩ độ),
  hàng rào (danh sách điểm + độ dày), đa giác khu vực (danh sách điểm).
- Bản mẫu: 2 địa điểm, mỗi nơi 1 mặt bằng + 1 bản đồ tầng, vài chục biểu tượng, 1 hàng rào, 2 đa giác khu vực.

### 7.3 Bộ vẽ dùng chung WinForms + WPF

- Bản đồ có ở cả giao diện Server (WinForms) và WPF → **viết một lần**: phần vẽ, bấm chọn, công cụ sửa trong `CmsAlarmNext.MapView`
  (SkiaSharp, có control cho cả WinForms và WPF); mỗi bên chỉ một lớp vỏ mỏng. Không dùng `WindowsFormsHost` trong WPF (lỗi DPI, chồng lớp).
- **Spike ở GD-01** (một buổi, không đưa vào sản phẩm): (a) Mapsui — lớp ảnh mặt bằng không toạ độ địa lý + OSM / MBTiles offline, chạy
  được trong cả WinForms và WPF trên .NET 10; (b) tự vẽ bằng SkiaSharp. Đo: 1 000 biểu tượng + 50 hàng rào, kéo / phóng to mượt,
  nhấp nháy 1 Hz không giật, DPI 150 %. Chọn phương án theo kết quả, ghi vào kế hoạch trước GD-05.

## 8. Ảnh hưởng tài liệu (chưa sửa — chủ dự án đang chỉnh kế hoạch)

- G1-A2: bỏ thực thể `Connection` (Customer / Site / Area / Device / Point / Zone); thêm `Map`, `MapItem`. G1-B5: bỏ "cây Site/Area/kết nối/thiết bị/điểm".
- `Kich-ban-nghiep-vu-ban-cu.md` §1: dòng `Line → Connection`; Q-D1 (lịch sau ARM tay) — trả lời qua Q-UI9; KB-21…24 và phần thẻ của Q9 — bỏ (chủ dự án 2026-11-21); KB-25, 34, 36, 57, 60 và Q8 (REST cũ, BDTT, MQTT ngoài, LED) — bỏ.
- Vai trò [4] Notification & Integration (`Cau-truc-Server-chi-tiet.md` §1, `Cau-truc-du-an-cms-alarm-next.md`): bỏ MQTT ngoài, BDTT, REST cũ, bảng LED — còn SMS / Email / Zalo (và push app khi có).
- ADR mới: "Bỏ Line — thiết bị tự mang địa chỉ; Directory cấp mỗi thiết bị một `ConnectionDefinition`" (ghi thêm vào ADR 0007, không sửa nội dung cũ).
- G1-A3 / G1-A5: thêm loại vùng, ARM toàn phần / chu vi, thường / cưỡng bức, bỏ qua có thời hạn, sự cố tách báo động,
  giám sát giờ đóng / mở, chế độ thử khu vực (mục 6). Tuỳ chọn ghi vào G1-A3 để chủ dự án chọn: tự khoá vùng chập chờn
  (SIA CP-01: 1–6 lần), xác nhận tuần tự hai cảm biến (BS 8243: 30–60 phút, cần kiểm bản 2021), phát hiện lũ báo động
  (ISA-18.2: ~10 báo động / 10 phút). Xử lý báo động kiểu hãng (kế hoạch xử lý + mã kết luận, leo thang, gộp vụ) — theo Q-UI8, G1-B6.
- ADR 0009 (Server có giao diện): giao diện Server là **console đầy đủ** — cấu hình, bản đồ, ARM / DISARM (và xử lý báo động nếu Q-UI8 = có);
  thay phần "cấu hình làm ở WPF" của ADR 0005 và D1 / D4 / D5 / D8 trong `Cau-truc-Server-chi-tiet.md`.

## 9. Các đợt

| Đợt | Nội dung | Tự kiểm |
|---|---|---|
| **GD-01 Khung** | Solution + 3 project; MainForm theo mục 4.1 (theme, drawer + icon, dải trạng thái có ô ARM, thanh trạng thái, khay, X → khay, thoát có xác nhận); `UiText` + đổi VI/EN lúc chạy; `PageForm`; đăng nhập + tự đăng xuất; 11 trang có tiêu đề; trang **Tổng quan** (8 thẻ) và **Nhật ký** đầy đủ với dữ liệu mẫu. **Spike bộ vẽ bản đồ** (mục 7.3, mã spike để ngoài sản phẩm) | Build; test: cặp khoá VI / EN khớp; mọi trang dựng được và sau khi đổi VI / EN không còn chữ là khoá thô; luật phiên + hết giờ; F5 xem ở 100 % và 150 %; số đo spike |
| **GD-02 Thiết bị** | Mục 5: danh sách, thêm / nhân bản / thêm hàng loạt, sửa hàng loạt, nhập / xuất Excel có xem trước, xoá có ảnh hưởng, tab Kênh + walk test (dữ liệu mẫu đổi trạng thái) | Test: đọc tệp mẫu (VI / EN, thiếu cột, dòng trống, mã trùng trong tệp), áp dụng nguyên khối (một dòng lỗi → không lưu gì), sinh dải IP / mã; lưới 5 000 dòng cuộn không giật; F5 |
| **GD-03 Khách hàng, địa điểm + Người dùng + ARM / DISARM, vùng, khu vực** | Bốn tab Khách hàng / Địa điểm / Khu vực / Vùng trong trang Hệ thống (*đã thay: quản lý theo Site, GD-05a…k*), danh sách cùng kiểu trang Thiết bị; người dùng / vai trò / phạm vi; mục 6: loại vùng, nút ARM / DISARM, hộp ARM (toàn phần / chu vi, thường / cưỡng bức), bỏ qua có thời hạn + thẻ Vùng đang bỏ qua, thẻ Sự cố, lịch hoạt động + sự kiện chưa ARM đúng giờ / DISARM ngoài giờ, chế độ thử + báo cáo walk test, nhật ký thao tác | Như trên + test trên nguồn mẫu: ARM thường bị từ chối khi còn vùng mở, ARM cưỡng bức bỏ qua rồi DISARM tự gỡ, bỏ qua hết hạn tự gỡ, chưa đăng nhập / thiếu quyền → từ chối |
| **GD-04 Trang cấu hình còn lại** | Luật báo động, Thông báo, Hệ thống (các tab còn lại — nay là phiếu HT-01…04, `Ke-hoach-he-thong.md`), Bản quyền (khung trang + tab con). Camera tách ra CAM-01…07 (`Ke-hoach-camera.md`) | Như trên |
| **GD-05 Bản đồ, giám sát** | Mục 7: `CmsAlarmNext.MapView` theo phương án spike; xem (trạng thái trực tiếp, nhấp nháy, giữ hàng rào, tự chuyển bản đồ, bản đồ con) + sửa (đặt / kéo thả hàng loạt, hàng rào, đa giác khu vực, liên kết); danh sách khu vực + ARM / DISARM trên bản đồ | Test bộ vẽ không cần cửa sổ (bấm chọn, toạ độ khi phóng to, trạng thái → màu); F5 với bản đồ mẫu; 1 000 biểu tượng không giật |

Sau mỗi đợt: chủ dự án F5 xem, góp ý → sửa → sang đợt sau. Hết GD-05: Codex review → sửa P0 / P1 → chủ dự án nghiệm thu.
Claude không commit; chủ dự án tự commit.

## 10. Kiểm tra

- `dotnet build CmsAlarmNext.sln` (cảnh báo là lỗi) + `dotnet test`.
- Test giao diện chạy trên luồng STA, chỉ dựng form (không `Show`), không hiện cửa sổ.
- Xem bằng mắt: F5 hoặc `dotnet run --project src\Server\CmsAlarmNext.Server`.
- Bản mẫu không kiểm được: mọi thứ liên quan thiết bị thật, CSDL, Windows Service, quyền thật, tải ảnh bản đồ ngoài trời qua mạng.

## 11. Rủi ro

- ReaLTaiizor: lỗi GDI+ khi drawer vẽ trước khi có HWND (VMS đã gặp); DPI cao lưới không giãn (VMS phải viết `DpiLayout`) → kiểm 150 % ngay GD-01.
- Designer VS mở `MaterialForm` nằm trong thư viện — kiểm đầu GD-01; không được thì để MainForm ở exe.
- `TreatWarningsAsErrors` + gói ReaLTaiizor / mã designer sinh cảnh báo phân tích → xử lý trong GD-01 (chỉ tắt đúng mã cảnh báo, ghi lý do).
- ~~Trang Hệ thống có 9 tab con~~ — đã thay: còn 4 tab (`Ke-hoach-he-thong.md`, 2026-12-05).
- Lưới hàng nghìn dòng trên DataGridView có theme tối: cần `VirtualMode` + double buffer, đo ở GD-02.
- Bộ vẽ bản đồ dùng chung: Mapsui có thể không hợp (lớp ảnh không toạ độ, WinForms trên .NET 10) → phương án tự vẽ SkiaSharp tốn công hơn;
  đo ở spike GD-01 trước khi cam kết GD-05.
- Giao diện Server thành console đầy đủ (bản đồ, ARM, có thể cả xử lý báo động) → khối lượng lớn hơn hẳn kế hoạch "trang trạng thái" ban đầu;
  phần trùng với WPF phải dùng chung UseCase / bộ vẽ, nếu không sẽ thành hai bộ luật lệch nhau.
- Luật mẫu trong `Demo/` (sẵn sàng, ARM cưỡng bức, bỏ qua hết hạn, giờ đóng / mở, trễ vào / ra) chỉ để xem giao diện, **không phải đặc tả**:
  luật thật viết theo bảng kịch bản G1-A3 / G1-A5 có test; không chép code Demo sang Core, tránh hai bộ luật lệch nhau.
- Các tab Khách hàng / Địa điểm / Khu vực (trang Hệ thống) và trang Luật báo động phụ thuộc quyết định chưa chốt (Q12, G1-A3) — làm khung, đổi sau.
- Tài liệu chưa khớp (review M1: Server có giao diện chưa có ADR 0009; CLAUDE.md mục Build & test và Commit; mục 8) — không chặn bản mẫu,
  cần chủ dự án sửa trước khi làm lõi thật.

## 12. Cần chủ dự án chốt

| # | Câu hỏi | Đề xuất của Claude |
|---|---|---|
| Q-UI1 | Khoá khớp dòng khi nhập Excel | **Mã thiết bị** (đổi tên / đổi IP vẫn khớp); không dùng IP + cổng + unit (hỏng khi thay IP) hay tên (dễ trùng). **Thay 2026-11-22 (GD-02e):** chủ dự án bỏ mã ⇒ khớp theo IP + cổng + unit; đổi IP qua Excel thành thiết bị mới (đánh đổi đã chấp nhận) |
| Q-UI2 | Xoá thiết bị | Ẩn, giữ lịch sử, khôi phục được |
| Q-UI3 | Dò thiết bị trên mạng | Làm sau, có cảnh báo (mục 5.2) |
| ~~Q-UI4~~ | ~~Chỉnh bản đồ chỉ ở WPF~~ | **Đã chốt 2026-11-21:** bản đồ đầy đủ ở cả giao diện Server và WPF |
| Q-UI5 | Báo cáo sự kiện / thống kê | Chỉ ở WPF; Server giữ nhật ký thao tác |
| Q-UI6 | Thiết bị ngoài ADAM (RISCO, Genio, Redscan, Dahua…) có thuộc bản 1.0 (Q7) | Chờ Q7 — bản mẫu chỉ có hồ sơ ADAM-6060 |
| Q-UI7 | Bố cục MainForm (mục 4.1) | Như phác thảo |
| Q-UI8 | Giao diện Server có xử lý báo động (hàng đợi, âm thanh, nhận / xử lý / đóng, tạm dừng đầu vào) không | **Có**, dùng chung UseCase với WPF — thêm vào GD-05 hoặc đợt riêng |
| Q-UI9 | ARM / DISARM tay khi khu vực có lịch (Q-D1) | Tay có hiệu lực tới mốc lịch kế tiếp, hiện "Thủ công đến …" (bản cũ: tắt lịch tới khi khởi động lại) |
| ~~Q-UI10~~ | ~~Trễ vào / trễ ra theo khu vực~~ | **Đã chốt 2026-11-21:** có, qua loại vùng Trễ / Theo sau (mục 6.1); đề xuất mặc định 30 s |
| ~~Q-UI11~~ | ~~Bản đồ ngoài trời~~ | **Đã chốt:** ViewPro Map Server của công ty (`Ke-hoach-ban-do.md` B5, 2026-11-25); GMap.NET, không nền Google / OSM trực tuyến (`Ke-hoach-ban-do-gis.md` Q6, 2026-12-05) |

## 13. Không làm trong kế hoạch này

Host ASP.NET Core, hai chế độ / Windows Service, CSDL, driver ADAM, API, WPF (kể cả vỏ WPF của bộ vẽ bản đồ), `build.ps1`,
dò thiết bị trên mạng, sửa ADR / lộ trình / CLAUDE.md.

## 14. Kết quả GD-01 (2026-11-21, Claude triển khai, chưa commit)

**Đã làm:** `global.json`, `Directory.Build.props`, `Directory.Packages.props`, `CmsAlarmNext.sln`; `src/Server/CmsAlarmNext.Server.Ui`
(MainForm, dải trạng thái có ô ARM / sự cố / đăng nhập / ngôn ngữ, menu 10 mục, thanh trạng thái, khay, X → khay, thoát cần đăng nhập + xác nhận,
đăng nhập + tự đăng xuất 30 phút, đổi VI / EN lúc chạy có lưu sở thích, trang Tổng quan 8 thẻ, trang Nhật ký: log trực tiếp + nhật ký thao tác,
8 trang khung ghi rõ đợt sẽ làm); `src/Server/CmsAlarmNext.Server` (exe + `Demo/`); `tests/CmsAlarmNext.Server.Ui.Tests`.

**Kiểm:** `dotnet build CmsAlarmNext.sln` xanh (cảnh báo là lỗi); `dotnet test` 37/37 (cặp khoá VI / EN và tham số `{n}` khớp, mọi trang + MainForm
không còn khoá thô ở cả hai ngôn ngữ, MainForm tự đổi chữ các trang, phiên đăng nhập fail-closed, luật tự đăng xuất, bộ đệm log nhiều luồng,
sở thích hỏng / thiếu → mặc định, dữ liệu mẫu nhất quán). Chạy thật trên máy dev (dữ liệu mẫu, không mở kết nối): Tổng quan, Nhật ký, đổi EN ↔ VI,
ARM → hộp đăng nhập → sai mật khẩu bị từ chối → đúng → "Quản trị: …", X ẩn xuống khay. Không tạo `%ProgramData%\CMSAlarmNext`.

**Lỗi tìm thấy khi chạy thật và đã sửa** (bài học — chủ dự án quyết định có chép vào CLAUDE.md không):

| Triệu chứng | Nguyên nhân | Cách xử lý |
|---|---|---|
| Tiêu đề thẻ, nhãn dòng trống | Trang nhúng chưa được gọi đổi chữ (test cũ gọi tay nên không bắt được) | MainForm gọi `page.Localize()` khi nhúng; thêm test đi đúng đường MainForm |
| Mất nền nhãn "Dữ liệu mẫu", ô ARM, dải trạng thái | `MaterialSkinManager` (ReaLTaiizor) tô lại `BackColor` mọi control thường theo control cha khi thêm form / đổi theme | Đặt lại màu dải trạng thái sau `ApplySkin` (`ApplyChromeColors`) |
| "Event & Alarm" hiện "Event  Alarm" | `Label.UseMnemonic` mặc định coi `&` là phím tắt | `UseMnemonic = false` cho nhãn dữ liệu |
| Sau khi nhập sai mật khẩu, gõ lại + Enter thì hộp bị huỷ | `Focus()` vào ô mật khẩu khi ô đang tắt (đang chờ xác thực) bị bỏ qua → focus sang nút Huỷ | Đặt focus sau khi bật lại ô |
| Thẻ Vai trò / Máy chủ bị cắt dòng | 6 vai trò một cột, khoảng cách dòng lớn | Vai trò 2 cột; dòng trong thẻ cao vừa nội dung; trang cuộn khi cửa sổ nhỏ |

**Chưa kiểm / chưa làm:**
- **Spike bộ vẽ bản đồ (mục 7.3): chưa làm.** Bản phát hành đủ 2 tuần: `Mapsui.WindowsForms` / `Mapsui.Wpf` 5.1.0 (2026-05-27);
  `SkiaSharp.Views.WindowsForms` 4.156.x / 4.157.0 mới phát hành 14–18/11/2026 (chưa đủ 2 tuần) → dùng bản SkiaSharp mà Mapsui 5.1.0 kéo theo.
- Mở form trong designer Visual Studio 2026 (`MaterialForm` nằm trong thư viện) — chưa thử.
- DPI 150 %: chưa đo. Ghi chú khi chạy: app `SystemAware` đặt ở màn hình phụ khác DPI màn hình chính bị Windows co giãn ảnh; công cụ bấm tự động
  bấm lệch — kiểm thử giao diện nên để cửa sổ ở màn hình chính.
- Khay: menu Thoát (cần đăng nhập + xác nhận), bong bóng "vẫn chạy", tự đăng xuất sau 30 phút — có code, chưa bấm thử trên máy.

## 15. Kết quả GD-02 — Trang Thiết bị (2026-11-21, Claude triển khai, chưa commit)

Chủ dự án giao "làm cả GD-02" (2026-11-21). Q-UI1 (khớp theo **mã thiết bị**), Q-UI2 (xoá = ẩn, giữ lịch sử, khôi phục được) làm theo đề xuất;
**CSV chưa làm** (chỉ `.xlsx`) — đề xuất của Claude, chủ dự án chưa trả lời riêng.

**Đã làm:**
- `Ui/Data/Devices.cs`: model (`DeviceDraft`, `DeviceRecord` có `Revision`, `ChannelRecord`, trạng thái có `Unknown`) và `IDeviceCatalog`
  (đọc theo số phiên bản cấu hình / trạng thái sống; ghi kèm người thực hiện; lỗi trả mã `DeviceIssue` + trường — giao diện tự dịch). Thêm `Devices` vào `UiServices`.
- `Ui/Devices/DeviceBatchGenerator.cs` (dải IP bỏ .0 / .255, mẫu `{n}` / `{n:00}`, mã / IP kế tiếp khi nhân bản, mẫu tên kênh);
  `Ui/Devices/DeviceWorkbook.cs` (ClosedXML 0.105.1, 2 sheet Thiết bị / Kênh, tiêu đề VI hoặc EN, cột thiếu ⇒ giữ nguyên giá trị cũ, tối đa 10 000 dòng).
- `Ui/Pages/DevicesPage.cs` + `DeviceEditorPanel.cs` + `DeviceDialogs.cs`: danh sách ảo (tìm, lọc địa điểm / loại / trạng thái, hiện đã xoá, sắp xếp theo cột,
  chọn cột), khung sửa bên phải (hỏi trước khi bỏ thay đổi chưa lưu, kiểm tra kết nối chỉ đọc), nhân bản, thêm hàng loạt có xem trước,
  sửa hàng loạt, xoá có ảnh hưởng + "Tắt thay vì xoá", khôi phục, nhập Excel có xem trước + áp dụng nguyên khối, xuất Excel theo bộ lọc;
  tab Kênh (lọc, sửa hàng loạt / đổi tên theo mẫu, walk test tô sáng kênh vừa đổi); phím tắt Ctrl+N / F2 / Ctrl+D / Del / Ctrl+F.
  Mọi thao tác ghi (và xuất Excel) qua `AdminGate`; trước khi ghi kiểm lại phiên (có thể đã tự đăng xuất khi hộp thoại đang mở).
- `Server/Demo/DemoDeviceCatalog.cs` (+ nối vào `DemoEnvironment`, số thiết bị ở Tổng quan lấy từ danh mục mẫu, tham số `--demo-devices=N`).
- Chữ VI / EN: 169 khoá mới trong `Strings.resx` / `Strings.en-US.resx`; bỏ `Planned_Devices`.

**Kiểm:** `dotnet build CmsAlarmNext.sln` xanh (cảnh báo là lỗi); `dotnet test` 89/89 (thêm 52): IPv4 / dải IP / mẫu mã / mã kế tiếp; Excel xuất → nhập
lại đủ trường (VI và EN) và nhập lại = "không đổi"; tiêu đề EN, dòng trống, thiếu cột bắt buộc, cột tuỳ chọn vắng, giá trị sai, quá số dòng;
luật mẫu: mã trùng (không phân biệt hoa / thường), mã của thiết bị đã xoá, trùng IP + cổng + unit, sửa trên bản cũ (`Revision`), thêm hàng loạt
nguyên khối, xoá / khôi phục, khôi phục bị chặn khi địa chỉ đã có người dùng, nhập: phân loại dòng, trùng trong tệp, **một dòng lỗi ⇒ không lưu gì**
(phiên bản cấu hình không đổi), kênh của thiết bị không có / số kênh sai; ghi không có người thực hiện ⇒ từ chối; trang 5 000 thiết bị (60 000 kênh)
dựng được và 5 lần làm mới < 2,5 s; mọi mã trạng thái / lỗi có chữ ở cả hai ngôn ngữ; hộp thoại + khung sửa không còn khoá thô.

**Chưa kiểm / chưa làm:**
- **Chưa F5 xem bằng mắt** (bố cục, màu, cuộn 5 000 dòng thật, DPI 150 %, hộp chọn tệp) — chủ dự án xem.
- CSV; dò thiết bị trên mạng (Q-UI3); địa điểm / khu vực là chữ tự do — chuyển sang chọn từ danh mục khi làm tab Hệ thống (GD-03).
- Đổi hồ sơ thiết bị chỉ thử được về logic (bản mẫu chỉ có ADAM-6060, Q-UI6).
- `UiGrid` lặp lại phần tạo lưới của `LogPage` — không sửa `LogPage` để giữ phạm vi.


## 16. Bản sao CSDL `cmsalarm_next` + trang Thiết bị đọc dữ liệu thật (2026-11-21, Claude, chưa commit)

Chủ dự án yêu cầu "kết nối với dữ liệu hiện tại và tạo bản sao database cho cmsalarm-next"; chốt nguồn `monitoringdb` (PostgreSQL 18.6,
`localhost:5432`), bản sao `cmsalarm_next`, trang Thiết bị **chỉ đọc** bản sao. Kế hoạch đã duyệt trong phiên.

**Đã làm:**
- `scripts/dev/New-CmsAlarmNextDb.ps1`: `pg_dump -Fc` → `createdb` (cùng encoding / collation, `template0`) → `pg_restore --no-owner` → so `count(*)` từng bảng.
  Chặn đích trùng nguồn, tên lạ, đích đã có (cần `-Replace` + xác nhận). Mật khẩu chỉ qua pgpass / `PGPASSWORD`.
  **Đã chạy:** `cmsalarm_next` có 23 bảng, số dòng khớp nguồn 23/23 (tbldevice 1, tblinputoutput 2, tblline 1, tblevent 362, tbllog 394…);
  số dòng `monitoringdb` trước = sau. Tệp dump giữ trong thư mục tạm của phiên (không thuộc repo).
- `src/Server/CmsAlarmNext.Server/Legacy/`: `LegacyDeviceMapper` (bỏ Line: IP = `tblline.comport`, cổng = `tblline.baudrate`, unit = `nodeid`,
  mã `D{id:000}`, `Adam6060` → ADAM-6060, `iotype` 0/1 → DI/DO, `ioindex` + 1, `normalstate` 1 → NC, trạng thái "chưa rõ");
  `LegacyDeviceCatalog` (Npgsql 10.0.3, đọc trong giao dịch READ ONLY, timeout 5 s, không SELECT username / password / installercode;
  từ chối `Database=monitoringdb`; mọi thao tác ghi ⇒ `DeviceIssue.ReadOnlySource`; kiểm tra kết nối ⇒ "chưa rõ", không mở socket tới ADAM).
- `Program.cs`: `--legacy-db="Host=…;Database=cmsalarm_next;Username=postgres"`; đọc lỗi ⇒ báo và thoát (không rơi về dữ liệu mẫu).
  `UiServices.DeviceSourceName` + nhãn đầu cửa sổ "Dữ liệu mẫu · Thiết bị: cmsalarm_next (chỉ đọc)". 2 khoá chữ VI / EN mới.

**Kiểm:** build xanh; `dotnet test` 96/96 (thêm 7: map bỏ Line / DI-DO / chỉ số / NO-NC, Line hoặc thiết bị tắt, Line COM, Line không tồn tại,
id ổn định, từ chối CSDL gốc / thiếu Database, mọi thao tác ghi bị từ chối; test tích hợp đọc `cmsalarm_next` khi đặt `CMSNEXT_LEGACY_DB` — đã chạy, đạt).

**Chưa kiểm / lưu ý:**
- Chưa F5 xem trang với `--legacy-db` (chủ dự án xem).
- Line COM / RS-485 chỉ thử bằng dữ liệu giả (bản sao chỉ có Line TCP). Ý nghĩa `normalstate` = 1 là NC — suy theo tên cột, chưa đối chiếu code CMS cũ.
- Adapter đọc lược đồ cũ là tạm cho bản mẫu; khi làm Migrator chuyển sang `src/Tools/CmsAlarmNext.Migrator` (ADR 0003).
- Bản sao chứa dữ liệu nhạy cảm của CMS cũ (mật khẩu thiết bị / người dùng) — chỉ để trên máy dev.


## 17. Danh mục Site một cấp thay Địa điểm / Khu vực (GD-02f) và lưu thiết bị vào CSDL (DB-02) — 2026-11-22

Chủ dự án chốt: bảng thiết bị trong CSDL **theo đúng các trường trên giao diện**; luật dùng chung `DemoDeviceCatalog`; **bỏ hai ô chữ Địa điểm và
Khu vực**, thay bằng **một danh mục Site một cấp** (sau mở rộng thành cây nhiều cấp kiểu VMS). Phiếu: `tasks/GD-02f-danh-muc-site.md`,
`tasks/DB-02-thiet-bi-luu-csdl.md`.

**Bài học từ nhóm của VMS** (`D:\My Projects\VMSPro`, bảng `tbl_groups`) — dùng khi mở cây:

| VMS | CMS Alarm Next |
|---|---|
| `tbl_groups(id uuid, name, description, parent_id)` tự tham chiếu; camera có **một** `group_id` nullable (null = không nhóm); xếp theo tên; nạp phẳng rồi dựng cây trong bộ nhớ | Giữ mô hình: bảng `sites` có `parent_id` (đợt này luôn null), `devices.site_id` nullable |
| Không FK / index ⇒ xoá nhóm cha để lại nhóm con mồ côi (WinForms mất cả nhánh) | FK `RESTRICT` + index |
| Tên trùng kiểm không nhất quán (chỗ phân biệt hoa / thường, chỗ không kiểm) | Duy nhất không phân biệt hoa / thường trong cùng cha: unique `(parent_id, name_normalized)` NULLS NOT DISTINCT |
| Chống vòng chỉ ở vài đường (API `update_group` không kiểm) | Khi mở cây: mọi thao tác đổi cha qua một hàm kiểm vòng |
| Xoá nhóm: chỉ web chặn khi còn con / camera | Chặn xoá site còn thiết bị (kể cả đã xoá mềm) ở danh mục và FK |
| Excel 3 cột cố định Khu vực / Chi nhánh / Nhóm, khớp theo tên bỏ qua cha; `ToDictionary` nổ khi tên trùng | Đợt này một cột Site (tên); khi mở cây: một cột đường dẫn `A / B / C`, khớp từng cấp theo cha |

**GD-02f (Claude, chưa commit):**
- Model: `DeviceSite`, `DeviceDraft.SiteId`, `DevicePatch.Site` (`SiteChange`), `DeviceImportRow.SiteName`, `ImportPreview.SitesToCreate`; `IDeviceCatalog`
  thêm `CreateSiteAsync` / `UpdateSiteAsync` (revision) / `DeleteSiteAsync`, `GetSites()` trả `DeviceSite`, bỏ `GetAreas()`; lỗi mới `SiteNameRequired`,
  `SiteTextTooLong`, `SiteNameDuplicate`, `SiteNotEmpty`, `SiteNotFound`.
- Giao diện: lọc Site (Tất cả / Chưa có site / từng site) ở tab Thiết bị và tab Kênh; cột Site; menu Khác → **Quản lý site…** (`SiteManagerDialog`:
  Thêm / Sửa / Xoá, số thiết bị); ô chọn Site (`SitePicker`) ở hộp thiết bị, Thêm hàng loạt, Sửa hàng loạt (bỏ site được); thêm mới mặc định site đang lọc.
  Site của thiết bị không còn trong danh mục hiện "(site không còn)", không lặng lẽ bỏ.
- Excel: cột Site = tên; đọc tệp cũ: cột "Địa điểm" đọc như Site, cột "Khu vực" bỏ qua; site chưa có ⇒ tạo khi áp dụng (xem trước ghi tên site sẽ tạo).
- Bản sao CSDL cũ: trạm ⇒ site cùng tên (gộp trạm trùng tên, id ổn định theo tên).
- **GD-02g (2026-11-23):** bỏ hẳn Vùng khỏi kênh (model, tab Kênh, hộp Thêm / Sửa kênh, Excel, hộp xoá) — gắn vùng ↔ kênh làm ở tab Vùng
  (GD-03); bảng `device_channels` ở DB-02 không có cột vùng. Phiếu `tasks/GD-02g-bo-vung-trong-kenh.md`.
- **DB-02 (2026-11-23, Claude, chưa commit):** migration `Devices` (bảng `sites`, `devices`, `device_channels`); có CSDL thì trang Thiết bị nạp ở nền từ
  CSDL và ghi qua `EfDeviceStore` — áp luật trong bộ nhớ, lưu nguyên khối kèm `audit_log`, commit xong mới công bố; chưa nạp được ⇒ báo lỗi, thử lại,
  chưa cho ghi. Chi tiết, cách chạy test tích hợp: `tasks/DB-02-thiet-bi-luu-csdl.md`.
