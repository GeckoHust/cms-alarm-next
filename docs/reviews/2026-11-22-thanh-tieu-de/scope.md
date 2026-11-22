# GD-01b Đăng nhập và ngôn ngữ trên thanh tiêu đề (như VMS.Server) — review code

## Vòng 1

- **Mốc code:** `main`, commit `a732bb5` (so với `8512a95`: `git diff 8512a95 a732bb5`). Đã build + test riêng commit này (worktree tạm):
  0 cảnh báo, Server.Ui 194/194.
- **Phiếu:** `docs/tasks/GD-01b-thanh-tieu-de-dang-nhap-ngon-ngu.md` (đã duyệt 2026-11-22). Tham chiếu VMS.Server:
  `D:\My Projects\VMSPro\VMSServer\MainForm.Designer.cs` (`labelLoginInfo`, `labelLanguage` đặt thẳng lên form, y = 33, Anchor Top | Right).
- **Phạm vi và tệp chính:**
  - `src/Server/CmsAlarmNext.Server.Ui/Shell/MainForm.Designer.cs`: bỏ `loginLabel` / `languageLabel` khỏi `headerRight`; thêm `titleBarPanel`
    (FlowLayoutPanel RightToLeft, AutoSize, không Dock, nằm trên cùng thứ tự z) chứa `languageButton`, `loginButton` (Button phẳng, không viền, TabStop false).
  - `src/Server/CmsAlarmNext.Server.Ui/Shell/MainForm.cs`: `PlaceTitleBarPanel` (đặt nhóm sát phải, canh giữa dải 40 px logic ngay trên `Padding.Top`;
    gọi lại khi `ClientSizeChanged`, `PaddingChanged`, nhóm đổi cỡ, `OnLoad`), màu nền / hover đặt sau `UiTheme.ApplySkin`, icon qua `UiIcons`,
    chữ đăng nhập dùng `AdminUser.Login` thay `DisplayName`.
  - `Resources/Strings.resx`, `Strings.en-US.resx`: `App_TitleWithVersion`, `Header_NotLoggedIn`, `Header_LoggedIn`.
  - `tests/CmsAlarmNext.Server.Ui.Tests/LoginModuleTests.cs`: chữ mong đợi của `Header_LoggedIn`.
- **Tiêu chí nghiệm thu:** mục "Yêu cầu" của phiếu.
- **Điểm cần soi:**
  1. Vị trí nhóm nút khi đổi cỡ cửa sổ, phóng to (Maximize), đổi DPI (MaterialForm tự sửa `Padding` — `FixFormPadding`), chữ dài ra khi đăng nhập / đổi ngôn ngữ;
     có trường hợp nhóm đè lên nút cửa sổ (_ □ ✕ ở dải 24 px trên cùng) hoặc lên tên chương trình không.
  2. `MaterialSkinManager` tô lại nền control thường khi thêm form / đổi theme: nền nút có bị đổi sau `ApplyChromeColors` không.
  3. Click: chưa đăng nhập → `AdminGate.Require(Login)`; đã đăng nhập → menu tài khoản; Ctrl+L; đổi ngôn ngữ lưu sở thích — không được đổi hành vi so với trước.
  4. Hiện tên đăng nhập (`Login`) thay tên hiển thị: có chỗ nào khác dựa vào chữ cũ không.
  5. Rò tài nguyên: ảnh icon của nút (giải phóng qua `UiIcons`), handler lambda trên sự kiện của chính form.
- **Kiểm chứng đã có / môi trường chạy an toàn:** build 0 cảnh báo; test Core 59, Infrastructure 68 (không CSDL thật), Server.Ui 194 đạt;
  ảnh harness 5 trạng thái (VI / EN, chưa / đã đăng nhập, 1280 / 1024 px) và ảnh cửa sổ thật `--no-db`. Chạy bản mẫu `--no-db` an toàn
  (không mở kết nối ra ngoài); **không** bấm đổi ngôn ngữ trên máy chủ dự án nếu không đặt lại (tệp sở thích dùng chung).
  Chưa kiểm: DPI 150 %, bấm chuột thật vào hai nút.
