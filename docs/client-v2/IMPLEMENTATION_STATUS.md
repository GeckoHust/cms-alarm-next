# V2-01 — Kết quả bàn giao kiểm tra giao diện
Ngày 2026-12-10 · Codex triển khai · **Chờ chủ dự án kiểm UI và Claude review độc lập**.
Chủ dự án đã duyệt D1–D5 trong chat và giao làm bốn màn rồi dừng. Không cập nhật UI_APPROVAL thành Approved.

## Đã có
- 3 project source mới: CMSAlarmNext.Client (WPF), Presentation, Services; 3 project test riêng, thêm vào CmsAlarmNext.sln.
- Login Mock: endpoint, tài khoản/mật khẩu, hiện/ẩn mật khẩu, nhớ tài khoản không lưu password, profile Operator/Restricted/NoAccess, hủy, mô phỏng lỗi.
- Shell Hybrid: header, sidebar thu gọn, launcher, workspace tabs, notification drawer, status, theme/ngôn ngữ, fullscreen.
- Home: module theo capability, favorites và recent.
- Dashboard: 6 KPI, site list, queue ưu tiên P4 trước, scope trạm, khoảng 24h/7 ngày, trend cùng dataset, trạng thái Unknown/Unsupported/stale/error/empty, camera placeholder.
- Workspace: focus chống trùng, ghim/đóng/đóng khác, dời trái/phải, giữ state và restore metadata theo tài khoản. Trang ngoài P1 chỉ nhận context và báo chưa triển khai.
- Mock độc lập, không HTTP/DB/GIS tile/video/device; dữ liệu và log dev nằm trong .run/client-v2.
- Dark/Light, resx VI/EN; lifecycle session/workspace, hủy và loại response cũ.

## Chạy bản đã build
Mở executable:
`.run/client-v2-artifacts/bin/CMSAlarmNext.Client/debug/CMSAlarmNext.Client.exe`

Hoặc trong Visual Studio chọn riêng CMSAlarmNext.Client làm startup project và profile Mock; không chọn startup nhiều project có Server.
Tài khoản `operator`, mật khẩu mẫu bất kỳ không rỗng (ví dụ `demo`), endpoint `mock://local`.
- `fail`: lỗi thông tin đăng nhập; `offline`: mô phỏng không liên lạc.
- Profile Restricted: chỉ 3 trạm; NoAccess: shell không có quyền.
- Dashboard: đổi kịch bản rồi bấm Làm mới.
- Đây là Mock-only; không có chế độ kết nối thật hoặc lệnh thiết bị.

## Ảnh để duyệt
[Manifest 16 ảnh](../ui-preview/client-v2/p1/manifest.json).
- [Login Dark VI](../ui-preview/client-v2/p1/01-login-dark-vi.png)
- [Shell Dark VI](../ui-preview/client-v2/p1/02-main-shell-dark-vi.png)
- [Home Dark VI](../ui-preview/client-v2/p1/03-home-dark-vi.png)
- [Dashboard Dark VI](../ui-preview/client-v2/p1/04-dashboard-dark-vi.png)
- [Dashboard Light EN](../ui-preview/client-v2/p1/04-dashboard-light-en-US.png)

Ảnh render từ XAML/control thật bằng WPF RenderTargetBitmap, 1920×1080, 96 DPI, seed 42. Không ảnh AI, không chụp desktop người dùng. Thêm 3 ảnh layout 1366×768 / 2560×1440 / 3840×2160. Render không thay kiểm thao tác trên cửa sổ thật.

## Giới hạn và điểm dừng
- Chưa kiểm DPI thực 125/150/200%, kéo giữa hai màn hình, keyboard toàn bộ, fullscreen thực tế, soak/tải lớn; chưa đo đầy đủ tương phản mọi trạng thái.
- UI vẫn chờ duyệt; không có ảnh Hybrid gốc để so pixel.
- Chưa làm GIS/video thật, các module P2–P6, detach workspace hoặc tích hợp Server.
- Đã chuẩn bị scope/ledger cho Claude; chưa có review độc lập. Không tuyên bố đạt nghiệm thu cuối.
- Không commit/push, không sửa Server/DB/Client cũ/package chung. Những thay đổi có sẵn của PA3/MED-01a được giữ nguyên.
- **Dừng ở P1 để chủ dự án kiểm giao diện**, không triển khai tiếp.

## Cập nhật logo Login — 2026-12-10
Đã thay biểu tượng cũ bằng vector khiên/dấu kiểm nối sáu nút theo mẫu được duyệt, có màu Dark/Light. Build 0 lỗi/cảnh báo, UI harness 1/1 pass. Các ảnh Login ở trên đã cập nhật; chờ chủ dự án kiểm giao diện.

## Cập nhật đóng tab — 2026-12-10
Đã thêm × trên từng tab ngoài Home; tab ghim phải bỏ ghim mới đóng. Đóng tab nền giữ nguyên trang đang xem; đóng tab đang xem chọn tab bên cạnh. Home được giữ lại. Build 0 warning/error, Presentation 18/18 và UI harness 1/1 pass.
- [Thanh tab Dark VI](../ui-preview/client-v2/p1/05-workspace-tabs-dark-vi.png)
- [Thanh tab Light VI](../ui-preview/client-v2/p1/05-workspace-tabs-light-vi.png)
Chờ chủ dự án kiểm giao diện; chưa chuyển P2.

## Camera Mock — 2026-12-11
Chủ dự án đã duyệt thêm hai màn Camera và Xem camera trong chat, ngoài bốn màn P1 ban đầu.
- Mở menu Camera: 48 camera giả thuộc 12 trạm; Restricted chỉ thấy 12 camera thuộc 3 trạm. Tìm mã camera/trạm, lọc theo trạm, chọn camera rồi bấm Xem camera.
- Xem camera: chọn bố cục 1/4/9/16 ô; bấm ô cần dùng, chọn camera bên trái, bấm Gán vào ô chọn. Xóa khỏi ô chỉ bỏ camera khỏi ô, không xóa danh mục.
- Các ô Online hiển thị cùng hình vector minh họa tĩnh, có nhãn MOCK; Offline/Unknown không giả làm hình đang phát. Không URL/SDK/network/video thật.
- Tab giữ lựa chọn và lưới trong phiên. Thu nhỏ lưới bỏ các ô ngoài bố cục mới. Bản cập nhật theo CMS Alarm x64 bên dưới đã hỗ trợ lưu/mở bố cục cục bộ theo tài khoản.
- Build 0 warning/error. Presentation 21/21, Services 11/11, UI 1/1 pass. Chưa kiểm cửa sổ thật/DPI đa màn hình; chờ duyệt UI và review độc lập.

| Màn | Dark VI | Light VI |
|---|---|---|
| Xem 1 ô | [Ảnh](../ui-preview/client-v2/p1/07-camera-viewer-1-dark-vi.png) | [Ảnh](../ui-preview/client-v2/p1/07-camera-viewer-1-light-vi.png) |
| Xem 4 ô | [Ảnh](../ui-preview/client-v2/p1/07-camera-viewer-4-dark-vi.png) | [Ảnh](../ui-preview/client-v2/p1/07-camera-viewer-4-light-vi.png) |
| Xem 9 ô | [Ảnh](../ui-preview/client-v2/p1/07-camera-viewer-9-dark-vi.png) | [Ảnh](../ui-preview/client-v2/p1/07-camera-viewer-9-light-vi.png) |
| Xem 16 ô | [Ảnh](../ui-preview/client-v2/p1/07-camera-viewer-16-dark-vi.png) | [Ảnh](../ui-preview/client-v2/p1/07-camera-viewer-16-light-vi.png) |

## Xem camera theo CMS Alarm x64 — cập nhật 2026-12-11
- Bố cục viewer mới: toolbar gọn, cây Trạm → Camera bên trái, splitter, PTZ Mock phía dưới; video wall nền tối ở cả Dark/Light.
- Kéo camera từ cây vào ô; hoặc chọn ô rồi nhấp đúp camera. Nhấp đúp vùng hình phóng một ô, nhấp đúp lần nữa khôi phục đúng lưới; Esc thoát zoom khi không fullscreen.
- × trên từng ô bỏ camera khỏi ô. Đóng tất cả giữ bố cục, bỏ các camera. Chọn nhanh 1/4/9/16; F11 hoặc nút toàn màn hình chỉ hiện camera, Esc/nút Thoát trở lại.
- Nhập Tên và bấm ＋ để lưu mới; chọn Bố cục đã lưu rồi ▷ để mở, ✓ lưu đè, ✎ đổi tên theo ô Tên, × xóa bố cục đã chọn. Giới hạn 50 bố cục/tài khoản, tên duy nhất 1–80 ký tự. Bố cục lưu số ô và ID camera (kể cả ô trống), trong .run/client-v2/camera-views, tệp theo hash tài khoản. Camera không còn quyền được thay bằng ô trống khi nạp. Lưu lỗi hiển thị lỗi, không báo thành công.
- Bố cục đã lưu có thể mở lại sau khi đăng nhập; chưa tự mở view cuối. Thu nhỏ lưới bằng nút layout bỏ các ô thừa; zoom một ô giữ toàn bộ lưới nền.
- PTZ/chụp ảnh vô hiệu hóa. Mock hình tĩnh, không có SDK hoặc luồng thật.
- Build 0 warning/error; 38 tests pass. Chưa kiểm drag/drop/phím/splitter trên desktop thực, DPI/đa màn hình; chưa review Claude.

[Viewer Dark](../ui-preview/client-v2/p1/07-camera-viewer-4-dark-vi.png) · [Viewer Light](../ui-preview/client-v2/p1/07-camera-viewer-4-light-vi.png) · [Toàn màn hình](../ui-preview/client-v2/p1/09-camera-fullscreen-dark-vi.png).

## Gộp Camera + Xem camera thành một tab "Camera" — 2026-12-11
Chủ dự án duyệt phương án B trong chat (Claude triển khai).
- Chỉ còn một module camera: khoá `CameraViewer`, hiển thị **"Camera"** (EN "Cameras") ở menu, launcher và tab. Màn danh mục cũ (`CameraView.xaml`) đã xoá; cây camera của màn xem đã có tìm kiếm theo trạm.
- `CameraViewModel` bỏ tham số `viewer`, cờ `IsViewer` và lệnh `OpenCommand`; quyền Mock bỏ `Cameras`. Giữ `ShowCamera` cho luồng báo động sau này.
- Cấu hình đã lưu có khoá cũ `Cameras` (tab, yêu thích, gần đây) được đổi sang `CameraViewer`, không mở hai tab trùng.
- Bỏ khoá resx chỉ màn danh mục dùng; thêm kiểm trong UI harness: mọi `Text[...]` trong XAML phải có trong resx (TextService trả tên khoá khi thiếu, dễ lọt).
- Xoá ảnh `06-cameras-*`. Build 0 warning/error; Presentation 26/26, Services 12/12, UI 1/1 pass. Chưa kiểm trên cửa sổ thật.

## Dashboard thống kê (V2-03) — 2026-12-11
- Dashboard dựng lại theo mockup `docs/ui-preview/client-v2/mockups/dashboard-thong-ke.html`: donut theo trạng thái, xu hướng vùng chồng 3 nhóm ưu tiên,
  ưu tiên (Cao P4–P3 / Trung bình P2 / Thấp P1–P0) + cột theo trạng thái, top 10 nguồn, top 10 loại, lưới trạm, hàng đợi ưu tiên. Bỏ 6 ô KPI và ô camera.
- Kỳ Thời gian thực / Ngày / Tuần / Tháng; làm mới 1 / 5 phút / tắt; nhấp biểu đồ mở tab Báo động kèm bộ lọc (trang Báo động chưa đọc bộ lọc — V2-02).
- Thống kê qua `IStatisticsService` (Mock tổng hợp 30 ngày cùng dữ liệu với snapshot). Biểu đồ tự vẽ, không thêm thư viện.
- Ảnh: [Dark VI](../ui-preview/client-v2/p1/04-dashboard-dark-vi.png), [Light EN 1366](../ui-preview/client-v2/p1/04-dashboard-light-en-US-1366.png),
  [Tháng](../ui-preview/client-v2/p1/04-dashboard-month-dark-vi.png), [Unsupported](../ui-preview/client-v2/p1/04-dashboard-unsupported-dark-vi.png).
- Chưa kiểm trên cửa sổ thật; chưa review độc lập. Phiếu: `docs/tasks/2026-12-11-client-v2-dashboard-thong-ke.md`.

## Alarm Center + Popup (V2-02) — 2026-12-11
- Tab "Báo động" là Alarm Center thật: 6 KPI (3 nhóm ưu tiên + Mới / Đã nhận / Đã đóng trong kỳ), lọc phạm vi / kỳ / ưu tiên / phân loại / trạng thái / tìm kiếm,
  danh sách sắp P4 trước → chờ lâu trước, chi tiết + diễn biến + xác minh camera / bản đồ "chưa tích hợp", Nhận / Ghi chú / Đóng (mã kết quả). Trả vụ / chuyển tiếp: chưa hỗ trợ.
- Vụ mới không đổi dòng đang chọn: nút "N vụ mới — bấm để hiện". Lệnh có version + mã lệnh; kết quả không rõ ⇒ đọc lại tối đa 3 lần, không gửi lại lệnh.
- Popup: một cửa sổ cho cả phiên, góc dưới phải, không lấy focus; hàng đợi theo ưu tiên; Đóng popup / Tắt tiếng không đổi trạng thái vụ; đăng xuất đóng popup.
- Drill từ Dashboard (biểu đồ, hàng đợi) và "Mở Báo động" trên popup áp bộ lọc vào cùng một tab Báo động. Dải DEMO: +1 vụ, +100 vụ, người khác nhận, lệnh kế tiếp không rõ.
- Ảnh: [Dark VI](../ui-preview/client-v2/p2/10-alarm-center-dark-vi.png), [1366](../ui-preview/client-v2/p2/10-alarm-center-1366-light-vi.png),
  [Người khác giữ](../ui-preview/client-v2/p2/11-alarm-held-by-other-light-en-US.png), [100 vụ mới](../ui-preview/client-v2/p2/13-alarm-pending-dark-en-US.png),
  [Popup](../ui-preview/client-v2/p2/14-alarm-popup-dark-vi.png).
- Chưa kiểm trên cửa sổ thật; chưa review độc lập. Phiếu: `docs/tasks/2026-12-11-client-v2-p2-alarm.md`.

## V2-04 — Giám sát và Chi tiết trạm (2026-12-11)
Codex triển khai theo Q1–Q6 đã duyệt; **chủ dự án duyệt UI và yêu cầu commit ngày 2026-12-11**. Đã ghi nhận UI-05/06 trong UI_APPROVAL; review độc lập Claude còn chờ.

- Giám sát: cây 3 khu vực/12 trạm theo quyền, tìm kiếm, 7 bộ lọc có số đếm, sắp ngoại lệ trước hoặc theo tên; lưới/danh sách chung lựa chọn, danh sách ảo hóa.
- Chi tiết trạm: workspace riêng theo ID, mở lại focus tab cũ; bốn nhóm kết nối/bảo vệ/tín hiệu/xử lý vụ độc lập. Tổng quan, Thiết bị, Báo động, Camera; các tab chưa hỗ trợ ghi rõ UI-09/12/13.
- ARM/DISARM Mock: xác nhận đúng trạm, khóa Pending, kiểm quyền và version; Unknown chỉ đối soát tối đa 3 lần, không tự gửi lại. Chỉ xác nhận thành công khi mã lệnh, trạng thái và version khớp. Nếu vẫn Unknown, giữ khóa gửi và cho đọc lại.
- Dashboard, Monitoring và Station Detail đọc chung trạng thái trạm Mock; Dashboard thấy thay đổi khi làm mới. Sự kiện báo động/trạm làm mới Monitoring và Station Detail qua UI context, có gộp sự kiện.
- Nút mô phỏng trong chi tiết: đổi kết nối, người khác đổi ARM, lệnh kế tiếp Unknown. Profile Restricted không có quyền ARM. Logout/đóng tab hủy việc đang chờ.

Ảnh chính (52 ảnh mới, Dark/Light × VI/EN, có 1366×768):
- Giám sát: [Dark](../ui-preview/client-v2/p2/20-monitoring-grid-dark-vi.png) · [Light](../ui-preview/client-v2/p2/20-monitoring-grid-light-vi.png) · [Danh sách](../ui-preview/client-v2/p2/20-monitoring-list-dark-vi.png).
- Chi tiết trạm: [Dark](../ui-preview/client-v2/p2/21-station-overview-dark-vi.png) · [Light](../ui-preview/client-v2/p2/21-station-overview-light-vi.png).
- [Xác nhận ARM](../ui-preview/client-v2/p2/21-arm-confirmation-dark-vi.png) · [Không rõ](../ui-preview/client-v2/p2/20-monitoring-unknown-dark-vi.png) · [Stale](../ui-preview/client-v2/p2/20-monitoring-stale-dark-vi.png).

Chạy executable ở đường dẫn đã ghi trên, đăng nhập `operator` / `demo`, mở **Giám sát**, chọn trạm rồi bấm **Mở trạm** (hoặc Enter/nhấp đúp). Bản đồ, IO, mặt bằng, lịch sử chưa triển khai; Notification đầy đủ thuộc V2-05. Chưa kiểm thiết bị thật, DPI thực/hai màn hình, thao tác cửa sổ thật.

## V2-04C — Màu trạng thái Giám sát (2026-12-12)
Đã triển khai theo bảng màu/quy tắc chủ dự án duyệt: ARM xanh lá, DISARM xanh dương, ALARM đỏ, Unknown xám. Viền/nền nhạt/nhãn áp dụng trên thẻ, danh sách và cây. ALARM ưu tiên khi còn vụ chưa đóng, kể cả đã nhận; ARM/DISARM và kết nối vẫn riêng.

**Chờ chủ dự án kiểm UI bản màu**, Claude review độc lập; chưa commit/push.
- [Lưới Dark](../ui-preview/client-v2/p2/22-monitoring-colors-grid-dark-vi.png) · [Lưới Light](../ui-preview/client-v2/p2/22-monitoring-colors-grid-light-vi.png).
- [Danh sách Dark](../ui-preview/client-v2/p2/22-monitoring-colors-list-dark-vi.png) · [Danh sách Light](../ui-preview/client-v2/p2/22-monitoring-colors-list-light-vi.png).
- Ảnh 22-* minh họa đủ màu bằng nhận/đóng vụ Mock trong provider thử riêng; không đổi dữ liệu mặc định khi mở ứng dụng. Có 12 ảnh VI/EN, 1920×1080 và 1366×768 VI, render WPF 96 DPI.
- Phiếu: `docs/tasks/2026-12-12-client-v2-monitoring-colors.md`. Chưa kiểm cửa sổ thật/DPI thực/thiết bị.
## V2-04C — Mock mặc định đủ bốn trường hợp (bổ sung 2026-12-12)
Bản này thay thế bộ ảnh thử 22-* và dữ liệu mặc định cũ. ST-01 ARM/Online/0 vụ mở, ST-02 DISARM/Online/0, ST-03 ARM/Online/có vụ mở, ST-04 Unknown/Offline/0. Chỉ ST-03 giữ vụ mở mẫu; lịch sử trạm khác vẫn còn để thống kê. Chấm Offline chuyển xám. Dữ liệu dùng chung Dashboard/Monitoring/Alarm Center.

Ảnh chụp trực tiếp từ provider mặc định, không thực hiện lệnh nhận/đóng trước khi chụp:
- [Lưới Dark](../ui-preview/client-v2/p2/23-monitoring-default-grid-dark-vi.png) · [Lưới Light](../ui-preview/client-v2/p2/23-monitoring-default-grid-light-vi.png).
- [Danh sách Dark](../ui-preview/client-v2/p2/23-monitoring-default-list-dark-vi.png) · [Danh sách Light](../ui-preview/client-v2/p2/23-monitoring-default-list-light-vi.png).
- Build Solution 0 warning/error; Presentation 98, Services 33 đạt; WPF 1 đạt; tổng 132 test, 0 fail/skip. Đã xuất 12 ảnh 23-* và kiểm Dark/Light. Test dịch vụ so trạng thái/vụ mở trên ba nguồn dùng chung, đầu giờ và seed khác; harness kiểm đủ màu rồi mới thử nhận/đóng vụ.
- Đóng/mở lại Client đã build để nạp Mock mới. Chờ chủ dự án kiểm UI; chưa commit/push, chưa kiểm DPI thực/thiết bị thật; review Claude còn chờ.
Phê duyệt V2-04C ngày 2026-12-12: chủ dự án đã duyệt giao diện và Mock mặc định mới (ảnh 23-*), yêu cầu commit. Review độc lập Claude và các kiểm chứng thực tế nêu trên vẫn còn chờ. Xem mục 8 UI_APPROVAL.md.

## V2-05 — Notification Center đầy đủ (2026-12-12)
Claude triển khai theo phiếu `docs/tasks/2026-12-12-client-v2-p2-notifications.md` (Q1–Q6 duyệt theo đề xuất). Khép P2.
- Notification Center theo phiên: tin báo động (vụ mới trong phạm vi được cấp quyền, mọi ưu tiên) và hệ thống (trạm mất / có lại kết nối, người khác đổi ARM, lệnh ARM không rõ kết quả); tối đa 500 tin, đăng xuất là xoá.
- Badge ⚑ = số vụ chưa nhận của phiên, không phụ thuộc tab Dashboard; chưa biết ⇒ "—".
- Drawer: tab Tất cả / Báo động / Hệ thống kèm số chưa đọc, Chỉ chưa đọc, Đánh dấu đã đọc tất cả theo tab; nhấp tin mở vụ (Alarm Center) hoặc Chi tiết trạm, không thực thi lệnh; Esc / × đóng, không tự đóng khi nhấp ra ngoài.
- Một trạng thái Tắt tiếng cho header và popup; popup tự bật lại khi có vụ mới.
- Hợp đồng `IMonitoringService.Changed` mang trạng thái trước / sau và người ra lệnh (thay `EventHandler` trống của V2-04).
- Chưa commit; chưa kiểm cửa sổ thật / âm thanh / Server thật.