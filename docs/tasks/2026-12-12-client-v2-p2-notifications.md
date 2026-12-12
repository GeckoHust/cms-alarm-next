# V2-05 — Client V2 P2: Notification Center đầy đủ (UI-02 Shell), chạy Mock — 2026-12-12
Trạng thái: **Chủ dự án duyệt phạm vi + Q1–Q6 theo đề xuất (2026-12-12); đã xong mã, chưa commit** — chờ chủ dự án kiểm UI, sau đó Codex review.
Người triển khai: Claude (mặc định). Người review: Codex. Chủ dự án duyệt UI.
Căn cứ: `ClientV2_Design/UI_UX_MASTER_DESIGN.md` (mục 1 "Notification Center nằm trong Shell", UI-02 Main Shell), `ClientV2_Design/IMPLEMENTATION_ROADMAP.md` (P2 = UI-05/06/07/08 + Notification đầy đủ).
Tiền đề: V2-02 (`b3f6d7e`) có `IAlarmService` + popup; V2-04 / V2-04C (`256af6c`, `5950f14`) có `IMonitoringService` + Mock trạm. Phiếu này **khép P2**.

## 1. Hiện trạng và vì sao làm
- Drawer thông báo hiện chỉ có tiêu đề, **một con số** và nút "Đọc hết"; không có danh sách, không phân nhóm, không mở được vụ.
- Số trên nút ⚑ ở header lấy từ `Dashboard.NewCount` ⇒ **đóng tab Dashboard thì thành "—"**, đổi phạm vi Dashboard thì số đổi theo — trái UI-02
  ("badge còn thấy khi đổi trang", "global alarm feed sống theo session").
- Nút Tắt tiếng ở header (`ClientViewModel.Muted`) và Tắt tiếng của popup (`AlarmPopupManager.Muted`) là **hai trạng thái riêng**, không liên quan nhau.

## 2. Phạm vi
**Nguồn tin theo phiên** (`NotificationCenter`, tạo khi đăng nhập, huỷ khi đăng xuất — như `AlarmPopupManager`):
- **Báo động:** vụ mới (Alarm / Fault) trong phạm vi trạm được cấp quyền, mọi mức ưu tiên (popup vẫn chỉ P2+).
- **Hệ thống:** trạm mất / có lại kết nối, ARM / DISARM do người khác đổi, lệnh ARM của mình có kết quả không rõ; trạng thái nguồn dữ liệu
  (Mock: "chỉ snapshot, chưa realtime" — ghi rõ, không giả realtime).
- Một mục gồm: nhóm, mức (ưu tiên / cảnh báo), tiêu đề, trạm, thời điểm, đã đọc / chưa đọc, đích mở (vụ hoặc trạm).
- Giữ tối đa **500 mục** mới nhất trong phiên (Q4); vụ dồn dập không làm treo UI (gộp cập nhật theo lô, không dựng lại cả danh sách mỗi vụ).

**Badge ở header** (Q1): số **vụ chưa nhận** trong phạm vi được cấp quyền, lấy từ nguồn vụ theo phiên (không phụ thuộc tab Dashboard);
không rõ (chưa tải / lỗi) ⇒ "—", không hiện 0. Số tin chưa đọc hiện trên tab của drawer.

**Drawer** bên phải (mở / đóng bằng nút ⚑, Esc đóng):
- Tab **Tất cả / Báo động / Hệ thống**, mỗi tab có số chưa đọc; lọc "Chỉ chưa đọc"; "Đánh dấu đã đọc tất cả" (theo tab đang xem).
- Nhấp mục báo động ⇒ mở Alarm Center đúng vụ (`incident=…;site=…`) và đánh dấu đã đọc; nhấp mục hệ thống ⇒ mở Chi tiết trạm.
  **Không thực thi lệnh** (không Nhận / Đóng / ARM từ drawer). Vụ ngoài quyền / không còn ⇒ báo "không mở được", không mở rộng phạm vi.
- Đã đọc / chưa đọc **chỉ là trạng thái thông báo**, không đổi trạng thái vụ; vụ đã được nhận vẫn giữ mục (ghi "đã nhận bởi …").
- Danh sách ảo hoá; Empty ("chưa có thông báo"), trạng thái nguồn ở chân drawer.

**Tắt tiếng thống nhất** (Q2): nút Tắt tiếng ở header và nút trên popup dùng **một** trạng thái của phiên; tự bật lại khi có vụ mới (giữ Q1 của V2-02). Vẫn chưa phát âm thanh thật.

**Mock:** `IMonitoringService` phát sự kiện có nội dung (trạm, loại thay đổi) thay cho `EventHandler` trống để không phải dò lại cả snapshot;
dải DEMO hiện có (+1 vụ, +100 vụ, trạm mất kết nối, người khác đổi ARM) đủ để sinh tin. Không HTTP / SignalR / DB.

## 3. Tệp dự kiến
- Presentation: `Models/NotificationModels.cs`, `Modules/Notifications/NotificationCenter.cs` (logic thuần: gom tin, giới hạn, đọc / chưa đọc, đếm, badge),
  sửa `Contracts/MonitoringContracts.cs` (sự kiện có nội dung — **thay đổi hợp đồng V2-04**, cập nhật nơi đăng ký), `Modules/Home/ClientViewModel.cs`
  (tạo / huỷ theo phiên, badge, tắt tiếng thống nhất), `Modules/Alarms/AlarmPopupManager.cs` (dùng trạng thái tắt tiếng chung), `Modules/Monitoring/*` (đăng ký sự kiện mới).
- Services: `Mock/MockStationWorld.cs`, `Mock/MockMonitoringService.cs` (phát sự kiện có nội dung).
- WPF: tách drawer khỏi `Shell/MainWindow.xaml` thành `Shell/NotificationDrawer.xaml(.cs)`; resx VI / EN.
- Test: `Presentation.Tests/NotificationCenterTests.cs`; sửa test Monitoring nếu hợp đồng sự kiện đổi; `Services.Tests` cho sự kiện Mock; ảnh trong `Ui.Tests/PreviewTests.cs`
  → `docs/ui-preview/client-v2/p2/` (tiền tố `30-`).
- Tài liệu: `docs/client-v2/IMPLEMENTATION_STATUS.md`, `TEST_REPORT.md`, `tiendotrienkhai.md`.
- **Không sửa:** Server, Core, Infrastructure, DB, `Client.Sdk`, `Directory.Packages.props`, `lib/vxplayer`, `spikes/`; không thêm gói NuGet.

## 4. Câu hỏi cho chủ dự án (đề xuất in đậm)
1. **Badge ⚑ = số vụ chưa nhận** (theo phiên, mọi trạm được cấp quyền); số tin chưa đọc chỉ hiện trong drawer. Phương án khác: badge = số tin chưa đọc.
2. **Một trạng thái Tắt tiếng chung** cho header và popup, tự bật lại khi có vụ mới — **đồng ý?**
3. Tin hệ thống trong phiếu này: **mất / có lại kết nối trạm, ARM do người khác đổi, lệnh ARM không rõ kết quả, trạng thái nguồn dữ liệu**. Tin máy chủ / giấy phép / dịch vụ đợi hợp đồng Server — **đồng ý?**
4. **Giữ 500 tin mới nhất trong phiên, đăng xuất là xoá**; không lưu qua lần đăng nhập sau (tránh hiện tin cũ của phiên / người khác) — **đồng ý?**
5. Vụ dồn dập: **mỗi vụ một tin** (có thể cuộn / lọc) hay **gộp** "N vụ mới tại ST-xx" khi > 10 vụ / 10 giây? Đề xuất: **mỗi vụ một tin**, cập nhật theo lô để UI không giật.
6. Drawer **đè lên nội dung** (như hiện tại, rộng 380 px) và đóng khi nhấp ra ngoài? Đề xuất: **đè lên, không tự đóng khi nhấp ra ngoài** (người trực có thể vừa xem vừa thao tác), Esc / nút × để đóng.

## 5. Tự kiểm
- Build solution 0 cảnh báo (`--artifacts-path .run\client-v2-artifacts`).
- Test logic: tin vụ mới vào đúng nhóm, trùng không nhân đôi, ngoài quyền không vào; badge không phụ thuộc tab Dashboard, không rõ ⇒ "—";
  đánh dấu đọc theo tab không đụng tab khác, không đổi trạng thái vụ; giới hạn 500 bỏ tin cũ nhất; 100 vụ dồn dập ⇒ 100 tin, số đếm đúng;
  nhấp tin mở đúng đích, vụ / trạm ngoài quyền không mở; tắt tiếng chung (header ↔ popup), vụ mới bật lại; đăng xuất xoá hết, sự kiện sau đó bị bỏ qua.
- Ảnh Dark / Light × VI / EN: drawer Tất cả / Báo động / Hệ thống, Empty, badge sau khi đóng Dashboard.
- Chưa kiểm được trong phiếu: âm thanh thật, Server / realtime thật, DPI thực / hai màn hình.

## 6. Kết quả
Claude triển khai 2026-12-12 trên `main` (cơ sở `5950f14`), **chưa commit**.
- Presentation: `Models/NotificationModels.cs`, `Modules/Notifications/NotificationCenter.cs` (tin + `NotificationItem`; gom sự kiện theo lô, tối đa 500 tin, badge vụ chưa nhận theo version);
  `IMonitoringService.Changed` đổi sang `EventHandler<StationChangedEventArgs>` (trạng thái trước / sau, người ra lệnh); `StationDetailViewModel.ArmUnresolved`;
  `AlarmPopupManager.Muted` mở setter; `ClientViewModel` tạo / huỷ Notification Center theo phiên, badge `NotificationCount` lấy từ đó, `Muted` dùng chung với popup; bỏ `ReadNotificationsCommand`.
- Services: `MockStationWorld` / `MockMonitoringService` phát sự kiện có nội dung (`OtherOperator` = "trucban2" cho mô phỏng người khác đổi ARM).
- WPF: `Shell/NotificationDrawer.xaml(.cs)` (tab Tất cả / Báo động / Hệ thống, Chỉ chưa đọc, Đánh dấu đã đọc tất cả, danh sách ảo hoá, Empty, nguồn dữ liệu ở chân); `MainWindow` gắn drawer rộng 380, Esc đóng; resx +15 khoá VI / EN, bỏ `Read` / `Unread` không còn dùng.
- Tin "trạng thái nguồn dữ liệu" (Q3) hiện là dòng cố định ở chân drawer, không phải một tin trong danh sách (tránh tính vào số chưa đọc ngay khi đăng nhập).
- Tự kiểm: build solution 0 cảnh báo (`--artifacts-path .run\client-v2-artifacts`); Presentation 108, Services 33, UI 1 đạt. Test mới: `NotificationCenterTests` (9), `ClientTests.Notification_badge_is_session_wide_and_mute_is_shared_with_popup`.
  Harness: 16 ảnh `docs/ui-preview/client-v2/p2/30-notifications-{empty,all,alarm,system}-*` (Dark / Light × VI / EN); kiểm badge sau khi đóng tab Dashboard, đánh dấu đọc không đổi badge, mở tin báo động tới đúng vụ, đăng xuất xoá Notification Center.
- Chưa kiểm: cửa sổ thật (nhấp tin, Esc, cuộn), âm thanh thật, Server / realtime thật, DPI thực / hai màn hình. Khi badge lỗi tải thì giữ "—" tới lần đăng nhập sau (chưa tự thử lại).
