# TB-01 — Client WPF nền: chuyển G1-B4 từ backup, giao diện Fluent (WPF-UI) — 2026-12-05

Trạng thái: Chờ kiểm tra (commit `08b9360` — chờ chủ dự án xem F5 + Codex review)
Loại: Tính năng
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md` (quy tắc phụ thuộc Client, chữ VI/EN, Gotcha 5–6), `docs/Ke-hoach-client-truc-ban.md` mục 1.1, 2.2, 5,
phiếu cũ `docs/tasks/G1-B4-wpf-nen.md` (hành vi nền).

## Bối cảnh
Chủ dự án duyệt kế hoạch client trực ban 2026-12-05, chọn WPF-UI (Fluent, tối) và muốn xem giao diện thật (F5).
Mã nền G1-B4 (commit `035d6c4`, 20 test) chỉ còn ở backup `D:\My Projects\Github\cms-alarm-next.bak-20261121\src\Clients\`.

## Yêu cầu / tiêu chí nghiệm thu
1. Chép `Client.Sdk`, `Desktop.Presentation`, `Desktop`, `tests/CmsAlarmNext.Desktop.Presentation.Tests` từ backup; không chép `tests/Directory.Build.props`
   (test csproj tự khai Test.Sdk / xunit / runner như test project hiện có). Thêm vào `CmsAlarmNext.sln` (thư mục `Clients`).
2. Gói (`Directory.Packages.props`): `CommunityToolkit.Mvvm` 8.4.2, `Microsoft.Extensions.Hosting` 10.0.14, `WPF-UI` 4.3.0. Build 0 cảnh báo.
3. Giao diện: `App.xaml` nạp `ThemesDictionary Theme="Dark"` + `ControlsDictionary`; `MainWindow` là `ui:FluentWindow` + `ui:TitleBar`;
   bỏ mã màu cứng (dùng tài nguyên chủ đề); `app.manifest` PerMonitorV2.
4. Đăng nhập có ô **địa chỉ Server**; `PreferencesStore` lưu ngôn ngữ + địa chỉ ở `%LocalAppData%\CMSAlarmNext\desktop.json`
   (ghi tệp tạm rồi thay, tệp hỏng ⇒ mặc định + log). Mở lại app nhớ ngôn ngữ.
5. Chặn giả hai lớp: dịch vụ giả chỉ khi môi trường Development **và** `Client:UseFakeApi=true`; cờ bật ngoài Development ⇒ log cảnh báo,
   đăng nhập báo "Server chưa hỗ trợ". Chế độ giả: banner "DỮ LIỆU GIẢ" luôn hiện.
6. Host gọi `StartAsync()` khi khởi động, `StopAsync()` khi đóng.
7. Test: 20 test cũ đạt; `PreferencesStoreTests` (ghi / đọc lại, tệp hỏng, tệp không có); `DependencyTests` (Presentation / Sdk không tham chiếu
   `PresentationFramework`, `PresentationCore`, `WindowsBase`, `System.Xaml`, Core, Infrastructure, Server, DeviceGateway, `Client.Sdk.Fake`);
   `ResxParityTests` (khoá `Strings.resx` = `Strings.en-US.resx`, không giá trị rỗng).

## Được sửa — CHỈ các tệp này
- `src/Clients/CmsAlarmNext.Client.Sdk/**`, `src/Clients/CmsAlarmNext.Desktop.Presentation/**`, `src/Clients/CmsAlarmNext.Desktop/**`
- `tests/CmsAlarmNext.Desktop.Presentation.Tests/**`
- `Directory.Packages.props` (thêm 3 gói), `CmsAlarmNext.sln` (thêm project)
- `docs/tasks/TB-01-wpf-nen-fluent.md` — chỉ Kết quả và trạng thái; `tiendotrienkhai.md`.

## Không được
- Tham chiếu Core / Infrastructure / Server / DeviceGateway từ project client; WPF trong `Desktop.Presentation` / `Client.Sdk`.
- Bật dịch vụ giả mặc định; ghi mật khẩu vào log hoặc tệp tuỳ chọn.
- Sửa Server, Server.Ui, Core; dừng tiến trình Server của chủ dự án; commit khi chưa được yêu cầu; push.

## Bẫy liên quan
- Gotcha 5: bin bị khoá ⇒ `--artifacts-path`; ảnh chỉ chụp cửa sổ app.
- Gotcha 6: tệp mới viết bằng Write là LF ⇒ đổi CRLF (`unix2dos`), kiểm bằng `file`.
- WPF-UI: không dùng `ThemeMode` của WPF (WPF0001); `ContentDialog` cần chỗ đặt trong cửa sổ.
- `Host.CreateDefaultBuilder` lấy content root theo thư mục hiện tại ⇒ `UseContentRoot(AppContext.BaseDirectory)`.
- Server chưa có HTTP ⇒ chế độ thật luôn "Mất kết nối" (đúng thực tế).

## Tự kiểm
- `dotnet build CmsAlarmNext.sln --artifacts-path <tạm>` 0 cảnh báo; `dotnet test` toàn sln.
- Chạy `CmsAlarmNext.Desktop` (`DOTNET_ENVIRONMENT=Development`): banner giả, đăng nhập `trucban1` → vào trang chính; VI ↔ EN; mở lại nhớ ngôn ngữ;
  đóng mã thoát 0; log không lỗi. Không Development ⇒ không banner, đăng nhập báo "Server chưa hỗ trợ".

## Kết quả — người triển khai ghi
- Commit: `08b9360` (mã TB-01 + TB-02, chung một commit vì cùng sửa `App.xaml.cs`, resx, sln); kế hoạch `d6523bf`.
- Tệp đã sửa: `Directory.Packages.props` (3 gói), `CmsAlarmNext.sln` (5 project, thư mục `src/Clients` + `tests`);
  `Client.Sdk` (`ServerHealthClient` nhận địa chỉ theo lần gọi); `Desktop.Presentation`: `Preferences.cs` (`JsonPreferencesStore`), `ServerEndpoint.cs`,
  `LoginViewModel` (ô địa chỉ Server, chỉ nhớ địa chỉ đã đăng nhập được), `MainViewModel` (trang chính tạo qua factory + `IPageLoad`, nhớ ngôn ngữ);
  `Desktop`: `app.manifest`, `App.xaml(.cs)` (WPF-UI Dark, chặn giả hai lớp, `StartAsync` / `StopAsync` có giới hạn), `Themes/AppTheme.xaml`,
  `Converters/StatusConverters.cs`, `MainWindow` (`FluentWindow`), `Views/LoginView.xaml`, `Services/ServerHealthProbe.cs` (+ `FakeServerHealthProbe`),
  resx VI / EN (98 khoá); bỏ `HomeViewModel` / `HomeView`. Test: `Fakes.cs`, `LoginViewModelTests`, `MainViewModelTests`, `ShellInfrastructureTests.cs`.
- Đã kiểm / kết quả:
  - `dotnet build CmsAlarmNext.sln --artifacts-path %TEMP%\cmsnext-tb01`: 0 cảnh báo, 0 lỗi.
  - `dotnet test CmsAlarmNext.sln`: đạt hết — Desktop.Presentation 92 (mới, gồm TB-02), MapView 78, Core 598, Infrastructure 285, DeviceGateway 63, Server.Ui 725.
  - Test cũ G1-B4 giữ ý, sửa theo hàm tạo mới; thêm: địa chỉ Server (hợp lệ / không), tuỳ chọn (không tệp, ghi–đọc lại, tệp hỏng, ngôn ngữ lạ, không ghi khi không đổi),
    luật phụ thuộc (assembly + tệp project), resx VI = EN, không rỗng, mọi khoá dùng trong `.cs` / `.xaml` đều có.
  - Chạy thật (UI Automation, ảnh PrintWindow riêng cửa sổ): Development + `UseFakeApi` ⇒ banner DEMO, đăng nhập `trucban1` vào màn trực ban; EN ⇒ mở lại
    vẫn EN; đóng mã thoát 0. Production + `--Client:UseFakeApi=true` ⇒ không banner, log cảnh báo "bị bỏ qua", đăng nhập báo "Server chưa hỗ trợ".
    Log chỉ có cảnh báo đúng thiết kế. Sửa sau khi chạy: thẻ đăng nhập co hẹp (Width trên `ui:Card` không giữ) ⇒ đặt bề rộng ở nội dung.
  - Tệp `desktop.json` do lần chạy thử tạo đã xoá (trước đó chưa có); `server-ui.json` của Server UI không đổi.
- Chưa kiểm / lý do: Server thật (chưa có API — chế độ thật luôn "đang kiểm tra / mất kết nối"); 150 % DPI và hai màn hình (máy dev 100 %, để TB-13);
  Windows 10 (nền đặc, không dùng Mica nên không phụ thuộc). Chưa chạy `build.ps1 -ChecksOnly` (repo chưa có `build.ps1`).

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
