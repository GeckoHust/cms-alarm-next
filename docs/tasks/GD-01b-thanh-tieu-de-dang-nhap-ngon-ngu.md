# GD-01b — Đăng nhập và ngôn ngữ trên thanh tiêu đề (như VMS.Server) — 2026-11-22

Trạng thái: Chờ kiểm tra (chủ dự án duyệt 2026-11-22 "Duyệt, làm luôn"; Claude làm xong cùng ngày, chưa commit — chờ chủ dự án yêu cầu)
Loại: Giao diện
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-giao-dien-server.md` mục 2 và 4.1, phiếu `DN-01-dang-nhap-loi-va-giao-dien-server.md`.

## Bối cảnh
Chủ dự án yêu cầu 2026-11-22: "Chỉnh giao diện UI, tham khảo giao diện VMS Server, chỗ đăng nhập, tiếng Việt" (kèm ảnh VMS Pro Server 10.0.25).
VMS.Server (`D:\My Projects\VMSPro\VMSServer\MainForm.Designer.cs`, `labelLoginInfo` / `labelLanguage`) đặt trạng thái đăng nhập và nút ngôn ngữ
**trên thanh tiêu đề** MaterialForm, sát phải, chữ trơn không khung, có icon (👤 / 🌐), xanh khi đã đăng nhập, cam khi chưa.
CMS hiện đặt hai ô có khung "Chưa đăng nhập" / "Tiếng Việt" ở dải trạng thái thứ hai; tiêu đề "CMS Alarm Next Server 0.0.1".

## Yêu cầu / tiêu chí nghiệm thu
1. Nút **đăng nhập** và nút **ngôn ngữ** nằm trên thanh tiêu đề (hàng có tên chương trình), sát phải, canh giữa theo chiều dọc;
   nền trùng màu thanh tiêu đề (BlueGrey800), không viền; di chuột thì sáng nền nhẹ. Dải trạng thái thứ hai không còn hai ô này.
2. Icon Font Awesome (`User` cho đăng nhập, `Globe` cho ngôn ngữ) cùng màu chữ — đổi màu theo trạng thái đăng nhập.
3. Chữ (VI / EN):
   - Chưa đăng nhập (cam): "Chưa đăng nhập - Bấm để đăng nhập" / "Not signed in - Click to sign in".
   - Đã đăng nhập (xanh): "{tên đăng nhập} (Đã đăng nhập) - Bấm để đăng xuất / đổi mật khẩu" / "{login} (Signed in) - Click to sign out / change password".
     Hiện **tên đăng nhập** (`AdminUser.Login`) như VMS, không còn tên hiển thị.
   - Ngôn ngữ giữ "Tiếng Việt" / "English", bấm để đổi, lưu sở thích như cũ.
4. Hành vi giữ nguyên: chưa đăng nhập → bấm mở hộp đăng nhập; đã đăng nhập → bấm mở menu Đổi mật khẩu / Đăng xuất; Ctrl+L đăng nhập /
   đăng xuất nhanh; tooltip cũ giữ.
5. Tiêu đề cửa sổ: "CMS Alarm Next Server - Phiên bản {0}" / "CMS Alarm Next Server - Version {0}".
6. Nhóm nút luôn sát mép phải khi đổi cỡ cửa sổ, đổi ngôn ngữ, đăng nhập / đăng xuất (chữ dài ra không tràn khỏi cửa sổ);
   ở độ rộng tối thiểu 1024 px không đè lên tên chương trình.

## Được sửa — CHỈ các tệp này
- `src/Server/CmsAlarmNext.Server.Ui/Shell/MainForm.Designer.cs`, `Shell/MainForm.cs`
- `src/Server/CmsAlarmNext.Server.Ui/Resources/Strings.resx`, `Resources/Strings.en-US.resx` (chỉ các khoá `App_TitleWithVersion`,
  `Header_NotLoggedIn`, `Header_LoggedIn`)
- `tests/CmsAlarmNext.Server.Ui.Tests/LoginModuleTests.cs` (chữ mong đợi của `Header_LoggedIn`)
- `docs/reviews/2026-11-22-thanh-tieu-de/` (mới: `scope.md`, `ledger.md`)
- docs/tasks/GD-01b-thanh-tieu-de-dang-nhap-ngon-ngu.md — người triển khai chỉ ghi Kết quả và trạng thái.

## Không được
- Đổi hành vi đăng nhập / phiên / quyền, đổi các trang, thêm / nâng gói, commit khi chủ dự án chưa yêu cầu, push.

## Bẫy liên quan
- `MaterialSkinManager` tô lại nền mọi control thường theo control cha khi gắn form ⇒ đặt màu sau `UiTheme.ApplySkin` (`ApplyChromeColors`).
- Control đặt thẳng lên MaterialForm, **không Dock** (Dock bị `Padding` 64 px của form đẩy xuống dưới thanh tiêu đề).
- Nút ảnh + chữ AutoSize: xem bẫy ở đầu `Controls/UiIcons.cs` (đo lại trong ô TableLayoutPanel) — ở đây dùng FlowLayoutPanel, kiểm bằng ảnh.
- Chạy thử đổi ngôn ngữ ghi `%LocalAppData%\CMSAlarmNext\server-ui.json` dùng chung với chủ dự án ⇒ đặt lại Tiếng Việt khi xong.
- Chủ dự án thường mở sẵn Server (khoá `bin/Debug`, `bin/Release`) ⇒ build/test với `--artifacts-path` trong scratchpad.
- Tệp `.cs` CRLF, UTF-8 không BOM; `.resx` CRLF, UTF-8 có BOM.

## Tự kiểm
- `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test tests\CmsAlarmNext.Server.Ui.Tests`; `.\build.ps1 -ChecksOnly` nếu repo đã có.
- Chạy bản mẫu `--no-db`, chụp cửa sổ (PrintWindow): VI và EN, chưa / đã đăng nhập (tài khoản mẫu `Demo/README.md`), cửa sổ 1024 px.

## Kết quả — người triển khai ghi
- Tệp đã sửa: `Shell/MainForm.Designer.cs` (bỏ `loginLabel` / `languageLabel` khỏi dải trạng thái; thêm `titleBarPanel` + `loginButton` /
  `languageButton` — nút phẳng không viền, đặt thẳng lên form, không Dock), `Shell/MainForm.cs` (`PlaceTitleBarPanel`, màu sau skin, icon
  `UserLarge` / `Globe` qua `UiIcons`, hiện `AdminUser.Login`), `Resources/Strings.resx` + `Strings.en-US.resx` (3 khoá),
  `tests/CmsAlarmNext.Server.Ui.Tests/LoginModuleTests.cs` (chữ mong đợi mới), hồ sơ review `docs/reviews/2026-11-22-thanh-tieu-de/`.
- Đã kiểm / kết quả:
  - `dotnet build CmsAlarmNext.sln` (artifacts trong scratchpad) 0 cảnh báo, 0 lỗi. `dotnet test CmsAlarmNext.sln`: Core 59/59, Infrastructure 68/68
    (không đặt `CMSNEXT_TEST_DB*` ⇒ không chạm CSDL thật), Server.Ui 194/194.
  - Harness tạm (scratchpad, AssemblyName `CmsAlarmNext.Server.Ui.Tests`) dựng `MainForm` với dữ liệu mẫu ngoài màn hình, đăng nhập tài khoản mẫu,
    vẽ ảnh 5 trạng thái: VI chưa / đã đăng nhập 1280 px, EN đã đăng nhập 1280 px, VI đã đăng nhập 1024 px, EN chưa đăng nhập 1024 px.
    Nhóm nút luôn sát phải (mép phải = rộng cửa sổ − 3 − 8 px), canh giữa dải tiêu đề (y 28, cao 31 trong dải 24–64); ở 1024 px VI đã đăng nhập
    (chữ dài nhất) còn cách tên chương trình ~140 px. Icon đổi màu theo trạng thái (cam / xanh).
  - Chạy exe thật `--no-db`, chụp bằng PrintWindow: thanh tiêu đề giống ảnh harness.
  - Sở thích ngôn ngữ `%LocalAppData%\CMSAlarmNext\server-ui.json` không đổi (so tệp trước / sau).
  - Icon `User` (Font Awesome tự chọn bản Regular — nét mảnh, khó thấy) đổi sang `UserLarge` (chỉ có bản Solid, gần hình 👤 của VMS).
- Chưa kiểm / lý do:
  - `.\build.ps1 -ChecksOnly` — repo hiện chưa có `build.ps1`; độ khớp khoá VI / EN do `LocalizationTests` kiểm.
  - Chưa bấm chuột thật vào hai nút (mở hộp đăng nhập, menu tài khoản, đổi ngôn ngữ) — hành vi click không đổi so với bản cũ, chỉ đổi control
    nhận click; chủ dự án xem khi F5.
  - Chưa đo DPI 150 %.
  - Phác thảo MainForm ở `docs/Ke-hoach-giao-dien-server.md` mục 4.1 vẫn ghi đăng nhập / ngôn ngữ ở dải trạng thái — ngoài danh sách tệp phiếu,
    cần cập nhật khi chủ dự án duyệt.

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
