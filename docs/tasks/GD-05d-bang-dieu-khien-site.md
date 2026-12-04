# GD-05d — Bảng điều khiển site + trang Site — 2026-12-04

Trạng thái: Chờ kiểm tra — Claude làm xong 2026-12-04; commit `1fce941`, sửa sau soát giao diện `5f79d77` (chủ dự án duyệt kế hoạch `docs/Ke-hoach-quan-ly-site.md` 2026-11-27; giao "Làm GD-05d" 2026-12-04)
Loại: Giao diện
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-quan-ly-site.md` mục 2.6, 2.7; phiếu GD-05a/b/c/e/f/g/h.

## Yêu cầu / tiêu chí nghiệm thu
1. Menu "Cấu hình theo site" có **Bảng điều khiển** đứng đầu; "Cấu hình chung" có **Site** đứng đầu. "Mở bảng điều khiển" ở Tổng quan mở Bảng điều khiển.
2. Bảng điều khiển của site đang làm việc (Local khi server chỉ có Local): tên ★ / mô tả, trạng thái ARM, nút **ARM**, **DISARM** (đăng nhập + quyền
   `arming.control` + xác nhận), **Sửa site**; ô số (thiết bị kết nối, mất kết nối, camera kết nối, đang báo, bản đồ, luật); danh sách thiết bị mất kết nối /
   chưa rõ; danh sách đầu vào đang báo; lối tắt sang Bản đồ / Thiết bị / Camera / Luật. Đang ở "Tất cả site" (có nhiều site) ⇒ hướng dẫn chọn site + thẻ site.
3. Trang Site: lưới Local ★ + mọi site (Tên, Mô tả, ARM, Thiết bị, Camera, Bản đồ, Luật, Đang báo); Thêm / Sửa / Xoá (Local không xoá; site còn thiết bị /
   camera / bản đồ báo chặn), ARM / DISARM nhiều site (xác nhận một lần, báo kết quả từng site), Mở bảng điều khiển (bấm đúp cũng vậy).
4. Trang Thiết bị: "Quản lý site…" chuyển sang trang Site.
5. Lệnh ARM lỗi hạ tầng ⇒ báo "không rõ đã lưu chưa", trạng thái về chưa rõ (GD-05b), không báo thành công.
6. VI + EN đủ khoá.

## Được sửa
- Mới: `Server.Ui/Pages/{SiteDashboardPage,SitesPage,SiteActions,SiteData}.cs`
- Sửa: `Server.Ui/Shell/PageCatalog.cs`, `Pages/OverviewPage.cs` (dùng SiteData), `Pages/DevicesPage.cs` (menu Quản lý site), `Resources/Strings*.resx`
- Test: `tests/CmsAlarmNext.Server.Ui.Tests/SiteDashboardTests.cs` (mới), test cũ nếu đổi thứ tự menu; phiếu này.

## Không được
- Sửa Core / Infrastructure / ArmControl; nối RuleContext; thêm gói; push.

## Kết quả — người triển khai ghi
- Tệp đã sửa:
  - Mới: `Pages/SiteDashboardPage.cs`, `Pages/SitesPage.cs`, `Pages/SiteActions.cs` (ARM / DISARM nhiều site — xác nhận, đăng nhập + quyền, báo từng site, lỗi hạ tầng
    ⇒ "không rõ đã lưu chưa"; thêm / sửa (cả Local) / xoá site), `Pages/SiteData.cs` (đọc số liệu site dùng chung — tách từ `OverviewPage`).
  - Sửa: `Shell/PageCatalog.cs` (2 trang mới, menu 12 mục), `Pages/OverviewPage.cs` (dùng `SiteData`; "Mở bảng điều khiển" ⇒ Bảng điều khiển),
    `Pages/DevicesPage.cs` ("Quản lý site…" ⇒ trang Site; bỏ hàm mở hộp Quản lý site — hộp vẫn còn, test cũ dùng), resx VI / EN (39 khoá; `Op_Arm` / `Op_Disarm`
    đổi "khu vực" ⇒ "site").
  - Test: `SiteDashboardTests.cs` (mới, 7 test), `SiteScopeShellTests.cs` (thứ tự menu mới).
- Đã kiểm / kết quả:
  - `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test CmsAlarmNext.sln` đạt hết (Server.Ui 694), `--artifacts-path` riêng.
  - Ảnh harness VI + EN: Bảng điều khiển "Chi nhánh 2" (ARM, ô số, 1 thiết bị mất kết nối), trang Site (Local ★ đầu, ARM từng site, Xoá tắt khi chọn Local).
- Chưa kiểm / lý do:
  - ARM vẫn **chưa tác động luật** (G1-A4 chưa dựng RuleContext) — như GD-05b.
  - Chưa xem trên cửa sổ thật; hộp xác nhận / đăng nhập chỉ kiểm qua hàm thay thế trong test.

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
