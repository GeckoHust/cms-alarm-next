# GD-05a — Khung giao diện theo Site: phạm vi site, menu tự vẽ có nhóm, ô chọn site — 2026-11-27

Trạng thái: Chờ kiểm tra (chủ dự án duyệt `docs/Ke-hoach-quan-ly-site.md` 2026-11-27; Claude làm xong cùng ngày; commit `922636d` trên `main` 2026-12-04)
Loại: Giao diện
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-quan-ly-site.md` mục 2.1, 2.2.

## Bối cảnh
Bước đầu của giao diện kiểu web admin VMS Pro: khung cửa sổ biết "site đang làm việc" và menu trái chia nhóm. Các trang mới / bám site làm ở GD-05c…e.

## Yêu cầu / tiêu chí nghiệm thu
1. `SiteScope` (Tất cả / Chưa có site / một site), sự kiện `Changed` chỉ phát khi đổi thật; site đang chọn không còn trong danh mục ⇒ về Tất cả.
   Có trong `PageContext`.
2. Menu trái `NavMenu` tự vẽ thay `MaterialDrawer`: mục "Tổng quan hệ thống" trên cùng; tiêu đề nhóm "CẤU HÌNH THEO SITE" (Bản đồ, Thiết bị, Camera,
   Luật cảnh báo) và "CẤU HÌNH CHUNG" (Thông báo, Người dùng, Hệ thống, Giấy phép, Nhật ký); mục đang chọn tô accent; bấm mục ⇒ đổi trang;
   `Navigate` từ trang vẫn chạy và menu theo đúng mục. Cuộn được khi cửa sổ thấp.
3. Dải trên có nhãn "Site" + ô chọn site (Tất cả site / Chưa có site / từng site theo tên); nạp lại khi `IDeviceCatalog.ConfigurationVersion` đổi,
   giữ lựa chọn nếu site còn.
4. Nhớ site đang chọn trong `UiPreferences` (lỗi lưu chỉ ghi log). Không đổi hành vi các trang ở phiếu này.
5. VI + EN đủ khoá.

## Được sửa — CHỈ các tệp này
- Mới: `Server.Ui/Shell/SiteScope.cs`, `Server.Ui/Controls/NavMenu.cs`
- Sửa: `Server.Ui/Shell/MainForm.cs`, `Shell/MainForm.Designer.cs`, `Shell/PageCatalog.cs`, `Preferences/*` (thêm site đã chọn), `Resources/Strings*.resx`
- Test: `tests/CmsAlarmNext.Server.Ui.Tests/` (SiteScope, NavMenu, MainForm)
- `docs/Ke-hoach-quan-ly-site.md` (trạng thái); phiếu này.

## Không được
- Sửa nội dung các trang (GD-05c…e); thêm gói; commit khi chủ dự án chưa yêu cầu; push.

## Bẫy liên quan
- MaterialSkinManager tô lại nền control khi thêm form / đổi theme ⇒ đặt màu trong `ApplyChromeColors`.
- `drawer.BaseTabControl` từng phải đặt sau khi có HWND (lỗi GDI+) — bỏ drawer thì kiểm tab header không hiện lại.
- Tệp `.cs`/`.md` CRLF; `.resx` CRLF + BOM. Không bấm đổi ngôn ngữ trên máy chủ dự án.

## Tự kiểm
- `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test CmsAlarmNext.sln`; `.\build.ps1 -ChecksOnly`.
- Ảnh harness (`--no-db`, tệp sở thích riêng) VI + EN: menu mới, ô chọn site.

## Kết quả — người triển khai ghi
- Tệp đã sửa:
  - Mới: `Shell/SiteScope.cs` (`SiteSelection` Tất cả / Chưa có site / một site, khoá lưu "all" / "none" / Guid; `SiteScope.Select`, `Reconcile`),
    `Controls/NavMenu.cs` (menu tự vẽ: tiêu đề nhóm, icon, mục chọn tô nền + vạch accent, rê chuột, cuộn; tự tô nền vì MaterialSkin tô lại BackColor).
  - Sửa: `Shell/PageCatalog.cs` (`PageGroup`, `PageDefinition.Group`, `PageContext.Scope` dạng `init` — test cũ không phải sửa; thứ tự menu: Camera
    trước Luật; icon Tổng quan = quả địa cầu), `Shell/MainForm.Designer.cs` (bỏ `MaterialDrawer`, thêm `navMenu`, `siteLabel`, `siteCombo`),
    `Shell/MainForm.cs` (dòng menu theo nhóm, menu theo trang đang chọn kể cả khi chuyển trang bằng `Navigate`; nạp lại danh mục site khi
    `ConfigurationVersion` đổi, danh mục chưa nạp ⇒ giữ lựa chọn và ghi "(đang nạp…)"; site bị xoá ⇒ về Tất cả; lưu lựa chọn; `RefreshNow` cho test),
    `Preferences/UiPreferences.cs` (`ShellPreferences.Site`, gộp khi ghi như các phần trang), resx VI / EN (6 khoá mới, `Page_Overview` đổi thành
    "Tổng quan hệ thống" / "System overview").
  - Test mới: `SiteScopeShellTests.cs` (8 test: khoá lựa chọn, `Includes`, `Changed` chỉ khi đổi thật, `Reconcile`; menu đúng nhóm / thứ tự / chữ VI + EN,
    bấm mục đổi trang, chuyển trang từ nhãn sự cố tô đúng mục; ô chọn site liệt kê site, đặt phạm vi dùng chung, giữ khi đổi ngôn ngữ, nhớ khi mở lại;
    lưu ngôn ngữ không xoá site đã chọn; site bị xoá ⇒ về Tất cả; ô chọn không chồng nhóm bên phải ở 1024 px).
- Đã kiểm / kết quả:
  - `dotnet build CmsAlarmNext.sln`: 0 cảnh báo, 0 lỗi. `dotnet test CmsAlarmNext.sln`: đạt hết (Core 517, Infrastructure 264, DeviceGateway 63,
    MapView 78, Server.Ui 652).
  - Ảnh harness (cửa sổ ẩn, `DrawToBitmap`, tệp sở thích tạm, dữ liệu mẫu) VI + EN, 1280 và 1024 px: menu hai nhóm có tiêu đề, mục chọn tô accent,
    ô chọn site cạnh nhãn dữ liệu mẫu (nhãn nguồn dài vẫn cắt ở 240 px).
- Chưa kiểm / lý do:
  - Repo hiện không có `build.ps1` và project ArchitectureTests ⇒ không chạy được `.\build.ps1 -ChecksOnly`; khoá VI / EN kiểm bằng `LocalizationTests`.
  - Ô chọn site trong ảnh `DrawToBitmap` hiện nền sáng (giới hạn cách chụp, như GD-02f) — cần chủ dự án xem trên cửa sổ thật (F5).
  - Các trang chưa lọc theo site đang chọn — việc của GD-05e.

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
