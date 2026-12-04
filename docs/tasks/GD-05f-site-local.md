# GD-05f — Site "Local" mặc định: thiết bị, camera cấu hình tại server này thuộc Local — 2026-11-27

Trạng thái: Chờ kiểm tra — chủ dự án duyệt phương án "Local = null", tên "Local" cố định ("Duyệt, làm luôn" 2026-11-27); Claude làm xong cùng ngày; commit `922636d` (2026-12-04) (chủ dự án chốt 2026-11-27: "các thiết bị, camera… cấu hình mặc định đều thuộc site local này" — chọn "Site Local mặc định")
Loại: Giao diện + luật danh mục
Người triển khai: Claude
Người kiểm tra: Codex

## Bối cảnh
Hiện tại thiết bị / camera không gắn site có `SiteId = null`, hiện là "(Chưa có site)". Chủ dự án muốn như web admin VMS Pro (máy chủ VMSDB ★): mỗi server có sẵn
site **Local**, mọi thiết bị / camera cấu hình tại đây mặc định thuộc Local; vẫn thêm được site tại chỗ khác (Chi nhánh 2…). Site từ xa (liên kết server) không đổi.

## Phương án đề xuất — Local = `SiteId null` (không đổi lược đồ CSDL)
- **Không thêm dòng vào bảng `sites`, không migration dữ liệu.** `SiteId null` của thiết bị / camera nay **có nghĩa là Local** (trước là "chưa có site").
  Nhóm ARM `ArmGroup(null)` (GD-05b) chính là ARM của Local — không phải sửa GD-05b.
- Giao diện: mọi chữ "(Chưa có site)" ⇒ **"Local ★"** (ô chọn site thanh trên, ô lọc / ô chọn site ở Thiết bị, Camera, Luật, Thêm hàng loạt, Sửa hàng loạt,
  hộp Quản lý site, cột Site). `SiteScopeKind.NoSite` đổi tên thành `Local`. Mục Local luôn đứng **đầu** danh sách site.
- Tổng quan: thẻ **Local ★ luôn hiện, đứng đầu** (kể cả khi chưa có thiết bị), không còn thẻ "(Chưa có site)". Ô "Site" đếm cả Local.
- Thêm mới khi đang ở "Tất cả site" ⇒ mặc định Local (đã đúng vì null). Excel: ô Site trống / "Local" ⇒ Local.
- Local không xoá / không đổi tên được (không có dòng CSDL); tên hiển thị lấy từ resx ("Local").
- **Bản đồ giữ nguyên**: bản đồ `SiteId null` vẫn là "(Chung)" — hiện ở mọi site (vd "Tổng thể"). Lý do: bản đồ tổng thể toàn hệ thống vẫn cần.

## Phương án khác (không đề xuất) — Local là dòng thật trong `sites`
Id cố định, migration thêm dòng Local + `UPDATE devices/cameras SET site_id = local WHERE site_id IS NULL`, `SiteId` thành bắt buộc. Được: đổi tên / mô tả Local.
Mất: ghi dữ liệu CSDL thật qua migration, sửa `DeviceDraft` / `CameraDraft` / Excel / bản sao CMS cũ / GD-05b (`ArmGroup`) và rất nhiều test; rủi ro cao hơn hẳn.

## Cần chủ dự án chốt
1. Chọn phương án "Local = null" (đề xuất)?
2. Tên hiển thị: "Local" cố định, hay lấy tên máy chủ (vd "DESKTOP-06SVGL5 (Local)")?
3. Bản đồ chung giữ nguyên "(Chung)" như trên?

## Được sửa (khi duyệt)
- `Server.Ui`: `Shell/SiteScope.cs`, `Shell/MainForm.cs`, `Sites/SiteOverview.cs`, `Controls/SiteCard.cs`, `Pages/{SitePicker,SiteManagerDialog,DevicesPage,DeviceDialogs,
  CamerasPage,CameraDialogs,RulesPanel,RuleControls,RuleInputsPanel,OverviewPage}.cs`, `Devices/DeviceWorkbook.cs`, `Cameras/CameraWorkbook.cs`, `Resources/Strings*.resx`
- Test liên quan trong `tests/CmsAlarmNext.Server.Ui.Tests`; phiếu này; `docs/Ke-hoach-quan-ly-site.md`.

## Không được
- Ghi CSDL / migration; đổi `Core`, `Infrastructure`; sửa nhánh GD-05b; commit khi chưa yêu cầu; push.

## Kết quả — người triển khai ghi
- Tệp đã sửa:
  - `Shell/SiteScope.cs`: `SiteScopeKind.NoSite` ⇒ `Local`, `SiteSelection.Local`; khoá sở thích "local" (vẫn đọc "none" cũ). Đổi tên chỗ dùng ở `MainForm`,
    `DevicesPage`, `CamerasPage`, `RulesPanel`.
  - `Sites/SiteOverview.cs`: thẻ Local luôn có, đứng đầu (cả khi danh mục site chưa nạp); bản đồ của Local = số bản đồ chung; số site tính cả Local.
    `Pages/OverviewPage.cs`: truyền tên / mô tả Local; bỏ chữ "Chưa có site nào" (không còn trường hợp này).
  - `Pages/SitePicker.cs`: `LocalName`, `IsLocalName`; `Devices/DeviceWorkbook.cs`, `Cameras/CameraWorkbook.cs`: ô Site "Local" (có / không ★, không phân biệt
    hoa / thường) = Local như ô trống — không tạo / không báo thiếu site "Local".
  - resx VI / EN: `Site_None` = "Local ★" (mọi ô chọn / lọc / cột Site, hộp Thêm / Sửa hàng loạt, ô lọc site ở khung Sửa bản đồ), `Rule_NoSiteGroup` =
    "ARM theo site Local", thêm `Site_LocalDescription` ("Máy chủ này"), bỏ `Overview_NoSites`.
  - Không cần sửa các trang khác: mục "(Chưa có site)" vốn đã đứng ngay sau "Tất cả" ở mọi danh sách ⇒ nay là "Local ★" đứng đầu.
  - Test: `SiteOverviewTests` (Local đứng đầu, luôn có, Idle khi trống, chưa nạp ⇒ chưa rõ, bản đồ chung), `CameraWorkbookTests` / `DeviceWorkbookTests` (+1 mỗi tệp:
    "Local"), sửa chữ mong đợi ở `RulesPageTests`, `OverviewLayoutTests` (thẻ 0 là Local), `SiteScopeShellTests` (khoá "local").
- Đã kiểm / kết quả:
  - `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test CmsAlarmNext.sln` đạt hết (Server.Ui 668), `--artifacts-path` riêng (chủ dự án đang chạy Server).
  - Ảnh harness: Tổng quan có thẻ "Local ★ — Máy chủ này" đứng đầu, ô "Site" = 5 (4 site + Local).
- Chưa kiểm / lý do:
  - Người dùng vẫn tạo được site tên "Local" (luật tên site nằm ở danh mục / Core — ngoài phạm vi): khi đó có hai mục "Local", và ô Excel "Local" luôn hiểu là
    site Local. Đề xuất phiếu sau: chặn tên site "Local".
  - Xuất Excel vẫn để ô Site trống cho Local (đọc lại đúng).
  - Bản đồ không gắn site vẫn là "(Chung)" (hiện ở mọi site); Local không có bản đồ riêng — đúng phương án đã duyệt.
  - Chưa xem trên cửa sổ thật (chủ dự án F5).

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
