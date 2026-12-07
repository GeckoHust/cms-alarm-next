# TQ-01 — Cửa sổ Tổng quan: số liệu "hiện tại" — 2026-12-06
Trạng thái: Chờ kiểm tra
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
CLAUDE.md, `docs/Ke-hoach-dashboard-client.md` (Q1–Q8 chủ dự án duyệt theo đề xuất 2026-12-06), `docs/Ke-hoach-client-truc-ban.md`.

## Bối cảnh
Kế hoạch dashboard mục 5, phiếu TQ-01: cửa sổ Tổng quan riêng (Q1 = B), chỉ xem, phần "hiện tại" tính ở client từ ảnh chụp trực ban
mà màn trực ban đang dùng (không gọi Server lần hai). Thống kê theo thời gian là TQ-02 / TQ-03; bấm để điều hướng, làm mới định kỳ là TQ-04.

## Yêu cầu / tiêu chí nghiệm thu
1. Nút "Tổng quan" trên thanh công cụ màn trực ban mở cửa sổ Tổng quan; bấm lại khi đã mở ⇒ đưa cửa sổ lên trước (một bản). Đăng xuất ⇒ cửa sổ đóng.
2. Hàng 6 ô số: báo động mở (mới / đã nhận), sự cố mở, site ARM x / tổng (DISARM, không rõ đếm riêng), site lỗi kết nối (mất hẳn / một phần / không rõ),
   thiết bị trực tuyến x / tổng, vụ chưa nhận chờ lâu nhất (đồng hồ chạy mỗi giây).
3. Lưới thẻ site xếp theo mức xấu nhất: Báo động > Sự cố > Mất kết nối hẳn > Không rõ (ARM / kết nối) > Mất một phần > Bình thường; lọc "chỉ site có vấn đề".
   Màu luôn kèm chữ (huy hiệu mức, ARM, kết nối).
4. Bảng 5 vụ chờ lâu nhất (ưu tiên, loại, site, nguồn, đã chờ, người nhận).
5. Chưa có dữ liệu ⇒ ô số "—" kèm lý do (đang tải / Server chưa hỗ trợ / lỗi nạp), không hiện 0. ARM không rõ không gộp vào DISARM.
6. Vùng thống kê theo thời gian báo "Server chưa hỗ trợ" (chưa có API — TQ-02 / TQ-03).
7. Số trên Tổng quan khớp hàng đợi (cùng ảnh chụp). Nhớ vị trí / cỡ / phóng to cửa sổ; vị trí cũ không còn trên màn hình ⇒ về giữa cửa sổ chính.
8. Chữ VI + EN (resx).

## Được sửa — CHỈ các tệp này
- `src/Clients/CmsAlarmNext.Desktop.Presentation/Dashboard/` (mới): `DashboardSummary.cs`, `DashboardViewModel.cs`, `IDashboardWindowService.cs`
- `src/Clients/CmsAlarmNext.Desktop.Presentation/Operator/OperatorViewModel.cs`, `Preferences.cs`
- `src/Clients/CmsAlarmNext.Desktop/Views/Dashboard/DashboardWindow.xaml(.cs)` (mới), `Services/DashboardWindowService.cs` (mới),
  `Views/Operator/OperatorHeaderView.xaml`, `App.xaml.cs`, `Converters/StatusConverters.cs`, `Resources/Strings*.resx`
- `tests/CmsAlarmNext.Desktop.Presentation.Tests/DashboardTests.cs` (mới), `OperatorViewModelTests.cs` (số lần đăng ký localizer 2 → 3),
  `tests/CmsAlarmNext.Desktop.Tests/DashboardWindowTests.cs` (mới)
- `docs/tasks/TQ-01-tong-quan-hien-tai.md`, `docs/Ke-hoach-dashboard-client.md` (trạng thái), `tiendotrienkhai.md`

## Không được
- Thêm gói / thư viện biểu đồ; đổi hợp đồng `Client.Sdk`; nút thao tác (Nhận / ARM) trên Tổng quan; commit khi chủ dự án chưa yêu cầu; push.

## Bẫy liên quan
- Resx client dùng chung với VMC-2 / TB-16: thêm khoá cuối tệp. `OperatorHeaderView.xaml` có thể bị TB-16 sửa: chỉ thêm một nút.
- Định dạng giờ / thời gian chờ trong VM (binding WPF dùng `FrameworkElement.Language`).
- Gotcha 5: build / test với `--artifacts-path`; ảnh giao diện bằng test harness (`CMS_UI_PREVIEW_DIR`), không chụp màn hình.
- Gotcha 6: tệp mới chuyển CRLF.

## Tự kiểm
- `dotnet build CmsAlarmNext.sln --artifacts-path <tạm>` 0 cảnh báo; `dotnet test CmsAlarmNext.sln` đạt hết.
- Ảnh harness VI / EN / không có dữ liệu: `CMS_UI_PREVIEW_DIR=<thư mục> dotnet test tests\CmsAlarmNext.Desktop.Tests --filter DashboardWindowTests`.
- F5 client (`CmsAlarmNext.Desktop`, profile `Dev`): nút Tổng quan, kéo sang màn thứ hai, đóng / mở lại đúng chỗ, đổi ngôn ngữ, đăng xuất đóng cửa sổ.

## Kết quả — người triển khai ghi
- Tệp đã sửa: đúng danh sách "Được sửa".
- Thiết kế:
  - `DashboardSummary.From(MonitorSnapshot)` thuần: bộ đếm, `SiteSeverityRule`, danh sách chờ lâu nhất (vụ mở cũ nhất trước). Site thiếu bản ghi trạng thái
    ⇒ ARM / kết nối Không rõ; trùng khoá site / trạng thái không ném lỗi (lấy bản đầu).
  - `DashboardViewModel` sống theo phiên (do `OperatorViewModel` tạo, nhận ảnh chụp trong `Apply`, lỗi nạp ⇒ `SetUnavailable`); cửa sổ đóng không huỷ VM.
    Đồng hồ chờ: `DispatcherTimer` 1 s của cửa sổ gọi `RefreshClock` (chỉ chạy khi cửa sổ mở, luồng UI).
  - `DashboardWindowService`: một bản, `Owner` = cửa sổ chính; nhớ `WindowBounds` trong `desktop.json` (`DashboardWindow`), kiểm còn trên vùng màn hình ảo
    (ít nhất 100 px, mép trên trong màn hình).
- Đã kiểm / kết quả (2026-12-06, `--artifacts-path` tạm): build solution 0 lỗi 0 cảnh báo; test đạt hết — Desktop.Presentation 221, Desktop 48, MapView 121,
  Core 649, Infrastructure 318, DeviceGateway 63, Server.Ui 799. Ảnh harness VI / EN đã xem: 6 ô số, thẻ site 3 cột, bảng chờ, vùng thống kê "chưa hỗ trợ".
- Chưa kiểm / lý do: F5 trên cửa sổ thật (hai màn hình, nhớ vị trí, đăng xuất đóng cửa sổ) — chờ chủ dự án; DPI 150 % (như TB-13).
  Kiểm "còn trên màn hình" dùng khung bao mọi màn (virtual screen): màn xếp hình chữ L có thể còn khe trống — hiếm, chấp nhận.
- Commit: "TQ-01: …" trên `main` (chủ dự án yêu cầu 2026-12-07).

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:

## TQ-01b — Tab Tổng quan trong cửa sổ chính (2026-12-07)
Chủ dự án chọn cách A của kế hoạch mục 3 (tab thứ 4 vùng giữa màn trực ban), **giữ** cửa sổ Tổng quan riêng (nút trên thanh công cụ) để đặt màn thứ hai.

Yêu cầu:
1. Vùng giữa có tab thứ 4 "Tổng quan" sau Bản đồ / Vụ / Site; cùng `DashboardViewModel` (cùng ảnh chụp) với cửa sổ riêng.
2. Nội dung dùng chung một `DashboardView` (tab + cửa sổ) — không chép XAML hai nơi.
3. Hẹp (< 1000 px, vd vùng giữa khi mở cả Site và Hàng đợi): ô số 3 × 2, thống kê thành dải dưới lưới site; thấp hơn chiều cao tối thiểu thì cả trang cuộn.
4. Đồng hồ chờ chỉ chạy khi nội dung đang hiện (tab được chọn / cửa sổ mở).
5. Nạp lại ảnh chụp khi đang xem tab Tổng quan ⇒ ở lại tab (các tab Vụ / Site vẫn về Bản đồ như cũ).

Được sửa thêm: `Views/Dashboard/DashboardView.xaml(.cs)` (mới), `Views/Operator/OperatorView.xaml`; tệp TQ-01 đã có
(`DashboardWindow.xaml(.cs)`, `OperatorViewModel.cs`, `DashboardWindowTests.cs`, `OperatorViewModelTests.cs`). Không thêm khoá resx (tên tab dùng `Dashboard_Title`).

Kết quả — người triển khai ghi:
- `DashboardView` (UserControl): toàn bộ nội dung cũ của cửa sổ; `IsCompact` theo `SizeChanged` (ngưỡng `CompactWidth` = 1000), các Style đổi bố cục
  bằng `DataTrigger`; `DispatcherTimer` 1 s chạy theo `IsVisibleChanged`, dừng khi `Unloaded`. Cửa sổ chỉ còn thanh tiêu đề + `DashboardView`
  (`MinWidth` 960 → 640, `MinHeight` 600 → 480 vì đã có bố cục gọn và cuộn).
- `CenterTab.Dashboard = 3`; `Apply` không đưa về Bản đồ khi đang ở tab Tổng quan.
- Cùng lúc mở tab và cửa sổ: hai đồng hồ cùng gọi `RefreshClock` (vô hại); ô "Chỉ site có vấn đề" dùng chung giữa hai nơi (cùng VM).
- Đã kiểm (2026-12-07, `--artifacts-path` tạm): build solution 0 lỗi 0 cảnh báo; test solution đạt hết — Desktop.Presentation 222, Desktop 50,
  MapView 121, Core 649, Infrastructure 318, DeviceGateway 63, Server.Ui 799; `DashboardWindowTests` 4 đạt
  (thêm: bố cục gọn khi hẹp, tab trong `OperatorView` thật 1400 × 800 ⇒ gọn, cùng VM). Ảnh harness đã xem: cửa sổ VI / EN, bố cục gọn 700 px, tab trong màn trực ban.
- Chưa kiểm: F5 (đổi tab, kéo splitter qua ngưỡng 1000 px, cửa sổ riêng + tab cùng lúc), DPI 150 %.
- Commit: chưa (chờ chủ dự án yêu cầu).
