# V2-04 — Client V2 P2: Monitoring Center (UI-05) + Chi tiết trạm (UI-06), chạy Mock — 2026-12-11
Trạng thái: **UI đã được chủ dự án duyệt — chờ review độc lập Claude**.
Người triển khai: Codex. Người review độc lập: Claude. Chủ dự án duyệt UI.
Căn cứ: `ClientV2_Design/UI_UX_MASTER_DESIGN.md` (mục 2 quy tắc xuyên suốt; UI-05, UI-06), `ClientV2_Design/IMPLEMENTATION_ROADMAP.md` (P2),
`ClientV2_Design/CLIENT_ARCHITECTURE.md` (mục 4 hợp đồng dịch vụ, mục 7 Mock), `docs/client-v2/API_GAP_ANALYSIS.md`.
Tiền đề: V2-02 (`b3f6d7e`) đã có `IAlarmService` + MockAlarmWorld dùng chung với Dashboard; V2-01 / V2-02 / V2-03 vẫn chờ chủ dự án kiểm UI —
phiếu này không sửa màn của các phiếu đó ngoài điểm nối điều hướng (xem mục 3).

## 1. Vì sao làm tiếp UI-05 / UI-06
P2 = UI-05/06/07/08 + Notification đầy đủ. UI-07 / UI-08 xong ở V2-02. Hiện tab "Giám sát" và nút "Mở trạm" trên Dashboard chỉ tới màn "chưa triển khai"
(`Destination`). UI-05 / UI-06 là chỗ người trực xem **trạng thái thực thể** (kết nối, ARM, thiết bị) — khác Alarm Center (xử lý vụ).
**Notification Center đầy đủ** (drawer Tất cả / Báo động / Hệ thống, đã đọc / chưa đọc, badge theo phiên thay vì theo tab Dashboard) tách thành **V2-05** để khép P2 —
xem Q6.

## 2. Phạm vi
**Monitoring Center (UI-05)** — module "Monitoring":
- Trái: cây tổ chức (Khu vực → Trạm, chỉ gồm trạm được cấp quyền), ô tìm kiếm, bộ lọc nhanh
  **Tất cả / Báo động / Mất kết nối / Cảnh báo / Đã ARM / Đã DISARM / Không rõ** (mỗi nút có số đếm; "Tất cả" vẫn giới hạn bởi quyền).
- Chính: chuyển **Lưới thẻ / Danh sách / Bản đồ**. Lưới và danh sách **chung nguồn và chung lựa chọn**; Bản đồ = Unsupported ("UI-09 làm sau"), không vẽ bản đồ giả.
- Thẻ trạm: tên, khu vực, kết nối (Online / Offline / Degraded / Unknown), bảo vệ (Armed / Disarmed / Unknown), thiết bị online / tổng, số đầu vào khi có,
  số vụ đang mở (cao nhất P?), thời điểm cập nhật. **Unknown hiển thị "Không rõ", không bị lọc vào Disarmed / Offline.**
- Sắp xếp mặc định "ngoại lệ trước" (Q4) và **hiện nhãn sắp xếp**; đổi được sang theo tên.
- Nhấp đúp / Enter / nút "Mở" trên thẻ → mở UI-06. **Nhấp thẻ không thực thi ARM / DISARM.**
- Danh sách ảo hoá (virtualization); thẻ cập nhật theo sự kiện vụ (`IAlarmService.Changed`) và theo snapshot làm mới — không đổi lựa chọn đang có.
- Trạng thái dữ liệu: Loading / Empty / Error / Stale (giữ last-known + giờ) / NoPermission / DEMO.

**Chi tiết trạm (UI-06)** — mỗi trạm một tab workspace (khoá = module + id trạm; mở lại thì focus tab cũ):
- Header: tên trạm, breadcrumb Khu vực › Trạm, **4 nhóm trạng thái độc lập**: kết nối, bảo vệ, tín hiệu báo động (có vụ mới?), xử lý vụ (mới / đã nhận).
- Tab **Tổng quan** (thông tin trạm, thiết bị cần chú ý, vụ đang mở), **Thiết bị** (danh sách chỉ đọc, phạm vi cố định trạm này),
  **Báo động đang mở** (từ `IAlarmService`, nhấp mở Alarm Center đúng vụ), **Camera** (camera của trạm từ `ICameraCatalog`, nút mở tab Camera).
  **Input/Output, Mặt bằng, Lịch sử sự kiện**: hiển thị Unsupported ghi rõ phiếu sau (Q5), không hiện số 0.
- **ARM / DISARM** (Q1): chỉ hiện khi phiên có quyền `Arm` và trạm hỗ trợ; hộp xác nhận ghi **tên trạm đích** và trạng thái hiện tại;
  gửi kèm version + mã lệnh; trong lúc chờ hiện "Đang gửi…" và khoá nút (không gửi lại mù); kết quả Unknown ⇒ đọc lại trạng thái / version tối đa 3 lần;
  Rejected (xung đột version, trạm mất kết nối) ⇒ hiện trạng thái mới. Trạm Offline / Unknown ⇒ khoá lệnh, ghi lý do.
- Đổi tab không đổi phạm vi trạm; trạm không còn trong quyền ⇒ NoPermission, không mở rộng phạm vi.

**Mock:** thêm tổ chức (3 khu vực cho 12 trạm), thông tin trạm (địa chỉ giả có nhãn DEMO, liên hệ giả), tên / model / lần thấy cuối cho 48 thiết bị;
trạng thái ARM có version và lệnh ARM / DISARM trả `Succeeded | Rejected | Unknown` (dùng lại `CommandOutcome`); mô phỏng "trạm mất kết nối", "người khác đổi ARM",
"lệnh ARM kế tiếp không rõ". Dùng chung trạng thái với Dashboard (ARM / kết nối đổi thì Dashboard thấy). Không HTTP / SignalR / DB / thiết bị.

**Điểm nối:** Dashboard "Mở trạm" và thẻ trạm mở UI-06 (thay `Destination`); nút "Mở" trong Alarm Center chi tiết vụ → UI-06 của trạm đó (nhỏ, chỉ thêm lệnh).

## 3. Tệp dự kiến
- Presentation: `Contracts/MonitoringContracts.cs` (`IMonitoringService`, `IArmService`, `IMonitoringSimulator`), `Models/MonitoringModels.cs`
  (khu vực, tóm tắt trạm, chi tiết trạm, thiết bị, kết quả lệnh ARM), `Modules/Monitoring/StationFilter.cs` (lọc / sắp / đếm — logic thuần),
  `Modules/Monitoring/MonitoringViewModel.cs`, `Modules/Monitoring/StationDetailViewModel.cs`; sửa `Modules/Home/ClientViewModel.cs` (đăng ký module, tab theo trạm),
  sửa nhỏ `Modules/Dashboard/DashboardViewModel.cs` (đích "Mở trạm"), `Modules/Alarms/AlarmCenterViewModel.cs` (lệnh mở trạm).
- Services: `Mock/MockStationWorld.cs` (hoặc mở rộng `MockAlarmWorld` nếu gọn hơn), `Mock/MockMonitoringService.cs`; sửa `Mock/MockBackend.cs` (snapshot lấy ARM / kết nối từ world).
- WPF: `Modules/Monitoring/MonitoringView.xaml(.cs)`, `StationDetailView.xaml(.cs)`, `Shell/MainWindow.xaml` (gắn view), `App.xaml.cs` (DI), resx VI / EN;
  hộp xác nhận ARM qua service (`Services/UiServices.cs`) để test được.
- Test: `Presentation.Tests/MonitoringTests.cs`, `StationDetailTests.cs`; `Services.Tests/MockStationWorldTests.cs`; ảnh trong `Ui.Tests/PreviewTests.cs`
  → `docs/ui-preview/client-v2/p2/` (tiền tố `20-` / `21-`).
- Tài liệu: `docs/client-v2/IMPLEMENTATION_STATUS.md`, `TEST_REPORT.md`, `tiendotrienkhai.md`.
- **Không sửa:** Server, Core, Infrastructure, DB, `Client.Sdk`, `Directory.Packages.props`, `lib/vxplayer`, `spikes/`; không thêm gói NuGet.

## 4. Câu hỏi cho chủ dự án (đề xuất in đậm)
1. **ARM / DISARM trong phiếu này** (Mock, có xác nhận + Pending + Unknown đối soát)? **Đề xuất: có** — đây là lệnh vận hành chính của UI-06 và cần khung an toàn trước khi nối Server.
   Phương án khác: chỉ hiển thị trạng thái, lệnh để phiếu sau.
2. **Cây tổ chức 2 cấp** Khu vực → Trạm (Mock 3 khu vực). Cấp sâu hơn (tổ chức → khu vực → trạm) đợi model thật của Directory — **đồng ý?**
3. **Chi tiết trạm mở thành tab riêng theo trạm** (mở lại thì focus), không phải panel bên phải Monitoring — **đồng ý?**
4. **Sắp mặc định "ngoại lệ trước"**: có vụ mới → Mất kết nối → Không rõ → Cảnh báo (Degraded) → còn lại; cùng nhóm theo tên. Có nút đổi sang "Theo tên".
5. Tab UI-06 chưa có dữ liệu (**Input/Output, Mặt bằng, Lịch sử sự kiện**) hiện Unsupported ghi phiếu sau; tab **Camera** chỉ liệt kê camera trạm + nút mở tab Camera
   (không phát hình trong UI-06) — **đồng ý?**
6. **Notification Center đầy đủ làm phiếu V2-05 riêng** (sửa Shell: drawer 3 nhóm, đã đọc / chưa đọc, badge số vụ chưa nhận lấy từ feed theo phiên —
   hiện badge phụ thuộc tab Dashboard, đóng Dashboard thì thành "—") — **đồng ý tách?**

## 5. Tự kiểm
- Build solution 0 cảnh báo (`--artifacts-path .run\client-v2-artifacts`).
- Test logic: lọc nhanh và đếm (Unknown không vào Disarmed / Offline), "Tất cả" fail-closed theo quyền (quyền rỗng ⇒ không truy vấn), tìm kiếm, sắp ngoại lệ trước ổn định,
  lưới / danh sách chung lựa chọn, sự kiện vụ cập nhật số vụ mở không đổi lựa chọn, phản hồi cũ không đè mới, Stale giữ giờ cũ;
  UI-06: tab giữ phạm vi trạm, trạm ngoài quyền ⇒ NoPermission, ARM: không có quyền ⇒ không có lệnh, trạm Offline / Unknown ⇒ khoá, Pending khoá gửi lại,
  Unknown ⇒ đọc lại (đã / chưa áp dụng), xung đột version hiện trạng thái mới; mở trùng trạm focus tab cũ; đăng xuất đóng tab.
- Ảnh Dark / Light × VI / EN: Monitoring lưới + danh sách (+1366 VI), lọc "Không rõ", Empty, Stale; UI-06 Tổng quan, Thiết bị, Báo động đang mở, hộp xác nhận ARM, Unsupported.
- Chưa kiểm được trong phiếu: Server / thiết bị thật, DPI thực / hai màn hình, bản đồ (UI-09).

## 6. Kết quả
- Commit triển khai: `256af6c` trên `main` ngày 2026-12-12; chưa push.
- Codex triển khai Q1–Q6 theo duyệt trong chat. Chủ dự án duyệt UI và yêu cầu commit ngày 2026-12-11; Claude chưa review độc lập.
- Đã có Monitoring + Station Detail, dịch vụ/world Mock, xác nhận ARM qua service, localization VI/EN, điều hướng từ Dashboard/Alarm Center và sang Camera.
- Tệp theo mục 3; thêm `Navigation/WorkspaceManager.cs` đúng điểm nối workspace (Caption hiển thị tên trạm). Dashboard đã phát context đúng nên không cần sửa mã Dashboard. Preview harness cập nhật cả ảnh hồi quy Shell/Alarm có điểm nối mới.
- Build toàn Solution: 0 warning, 0 error. Presentation 89, Services 31 pass; WPF 1 pass; tổng 121 test, 0 fail, 0 skip.
- 52 ảnh mới tiền tố 20-/21- tại `docs/ui-preview/client-v2/p2/`, cả Dark/Light và VI/EN; manifest chung tại `p1/manifest.json`. Có lưới/danh sách 1366 VI, Unknown/Empty/Stale, Overview/Devices/Alarms/Camera/Unsupported/Offline và hộp xác nhận.
- Bàn giao: `docs/client-v2/IMPLEMENTATION_STATUS.md`, `TEST_REPORT.md`. Giao diện đã duyệt; bước tiếp: Claude review độc lập.
- Chưa kiểm: thiết bị/Server/DB thật, DPI thực/hai màn hình, thao tác cửa sổ thật. Notification Center đầy đủ để V2-05.
