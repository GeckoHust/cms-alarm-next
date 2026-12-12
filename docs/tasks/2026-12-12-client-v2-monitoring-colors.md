# V2-04C — Màu trạng thái trạm trong Giám sát — 2026-12-12
Trạng thái: Chủ dự án đã duyệt giao diện và Mock mới ngày 2026-12-12; chờ Claude review độc lập. Codex thực hiện, Claude review độc lập; chủ dự án kiểm UI.

## Phạm vi đã duyệt
Chủ dự án duyệt trong chat: ARM xanh lá, DISARM xanh dương, ALARM đỏ, Unknown xám. Còn vụ chưa đóng (kể cả đã nhận) thì ALARM ưu tiên màu thẻ; nhãn ARM/DISARM và kết nối độc lập. Áp dụng thẻ, danh sách và cây trạm trong Giám sát, dùng Mock. Build/test, ảnh Dark/Light rồi dừng. Không commit/push.

## Tệp và cách thực hiện
- Presentation Monitoring: StationFilter (chiếu trạng thái màu), MonitoringViewModel (cập nhật hàng cây khi trạng thái đổi, giữ lựa chọn).
- WPF MonitoringView.xaml, theme Dark/Light và resx VI/EN: viền/nền nhạt/nhãn trạng thái, chú giải.
- MonitoringTests và PreviewTests: quy tắc ALARM ưu tiên, đã nhận vẫn đỏ, đóng hết trả về ARM/DISARM/Unknown, đồng bộ cây và danh sách; preview có đủ trạng thái.
- Tài liệu: phiếu này, tiendotrienkhai.md, docs/client-v2/TEST_REPORT.md và IMPLEMENTATION_STATUS.md.
- Không sửa Server, DB, SDK, Camera, lệnh ARM hoặc dữ liệu Mock mặc định; không gộp thay đổi media đang dở.

## Kết quả bản màu trước khi sửa Mock mặc định (đã được thay thế bên dưới)
- Đã triển khai bảng màu và quy tắc đã duyệt cho lưới thẻ, danh sách, cây trạm. Có chú giải và chữ/biểu tượng; ARM/DISARM và kết nối độc lập. Nền/viền dùng token riêng Dark/Light.
- Cây cập nhật node tại chỗ khi trạng thái đổi để giữ lựa chọn; trạng thái ALARM lấy số vụ chưa đóng, không dùng riêng số vụ mới.
- Build Solution và Client 0 warning/error; Presentation 98, Services 31, WPF 1 pass: tổng 130 test, 0 fail/skip. Không có build.ps1 trong repo.
- 12 ảnh mới `docs/ui-preview/client-v2/p2/22-monitoring-colors-*`: lưới/danh sách × Dark/Light × VI/EN, thêm 1366×768 VI. Manifest chung `docs/ui-preview/client-v2/p1/manifest.json`; ảnh hồi quy 20-* được cập nhật.
- Ảnh 22-* dùng provider Mock riêng, nhận/đóng vụ qua MockAlarmWorld để minh họa đủ bốn trạng thái. Ứng dụng vẫn giữ dữ liệu Mock mặc định (12 trạm có vụ đang mở ⇒ đều ALARM). Không sửa dịch vụ/backend hay dữ liệu thật.
- Test mới: ALARM ưu tiên cả khi Armed/Disarmed/Unknown; Offline không thay bảo vệ; đã nhận hoặc còn một vụ vẫn ALARM; đóng hết trả về ARM/DISARM/Unknown; node cây giữ nguyên và phát cập nhật binding. Harness đối chiếu màu brush thực, kiểm chuyển màu theo sự kiện đóng vụ và giữ lựa chọn.
- Đã xem ảnh Dark/Light và kiểm resource VI/EN. Chưa kiểm thao tác cửa sổ thật, DPI thực/hai màn hình hoặc thiết bị thật; review độc lập Claude còn chờ.
- Chưa commit/push; dừng chờ chủ dự án kiểm ảnh bản màu. Duyệt V2-04 trước đó không tự động duyệt revision màu này.
## Bổ sung Mock mặc định — chủ dự án đã duyệt trong chat
Đã sửa `MockBackend.Create`, `MonitoringView.xaml`, `MockStationWorldTests` và `PreviewTests`: ST-01 ARM/Online/0 vụ mở; ST-02 DISARM/Online/0; ST-03 ARM/Online/có vụ mở; ST-04 Unknown/Offline/0. Chấm Offline xám. Dashboard, Alarm Center và Monitoring cùng đọc dữ liệu này. Xuất ảnh từ provider mặc định, không nhận/đóng vụ trước khi chụp; build/test rồi dừng kiểm UI. Phạm vi này thay thế giới hạn giữ seed mặc định ở phần trước.
### Kết quả Mock mặc định mới
- Chỉ ST-03 có vụ chưa đóng khi khởi động; thêm vụ New và Acknowledged xác định để không phụ thuộc giờ mở app/seed. Các trạm khác giữ lịch sử nhưng không có vụ mở mẫu.
- ST-01 Armed/Online ⇒ xanh lá; ST-02 Disarmed/Online ⇒ xanh dương; ST-03 Armed/Online/có vụ mở ⇒ đỏ; ST-04 Unknown/Offline/0 vụ mở ⇒ xám. Chấm Offline xám.
- Test dịch vụ so snapshot Dashboard, Monitoring và MockAlarmWorld cùng dữ liệu, kiểm cả đầu giờ và seed khác. Harness ảnh 23-* dùng provider mặc định, không thực hiện nhận/đóng vụ trước khi chụp; phần thử sự kiện được chạy sau ảnh.
- Build Solution 0 warning/error; Presentation 98 và Services 33 đạt. WPF 1 đạt; tổng 132 test, 0 fail/skip. Đã xuất đủ 12 ảnh 23-* Dark/Light × VI/EN, thêm 1366 VI; manifest p1 đã cập nhật.
- Muốn xem dữ liệu mới: đóng/mở lại Client đã build, đăng nhập Mock. Không tự đóng phiên ứng dụng của chủ dự án.
- Dừng chờ chủ dự án kiểm UI; chưa commit/push; chưa kiểm DPI thực hoặc thiết bị thật.
### Phê duyệt bản cuối
- Chủ dự án xác nhận trong chat ngày 2026-12-12: “Duyệt giao diện và dữ liệu Mock mới, commit các thay đổi.” UI và Mock mặc định đã Approved; cho phép commit, không push. Các dòng chờ UI bên trên là lịch sử tự kiểm trước duyệt.
- Commit triển khai: `5950f14` trên `main` ngày 2026-12-12; chưa push.
