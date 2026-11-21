# G1-B4 — WPF nền: điều hướng, đăng nhập, đổi VI/EN, bắt lỗi toàn cục, trạng thái Server — 2026-11-20

Trạng thái: Chờ kiểm tra
Loại: Tính năng
Người triển khai: Claude (luồng B, nhánh `lane/b`)
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md` (quy tắc phụ thuộc Client, chữ hiển thị VI/EN), ledger `S1.6`, `docs/Cau-truc-du-an-cms-alarm-next.md` phần Client.

## Bối cảnh
Chủ dự án giao 2026-11-20. API đăng nhập (G1-A6, luồng A) chưa có → dùng dịch vụ đăng nhập **giả**, chỉ bật khi cấu hình
`Client:UseFakeApi=true` (môi trường Development); mặc định tắt → đăng nhập báo "Server chưa hỗ trợ" (không có đường vào ngầm).

## Yêu cầu / tiêu chí nghiệm thu
1. Cửa sổ chính (`MainViewModel` làm shell): thanh trên có tên app, trạng thái Server, nút VI / EN, người dùng + Đăng xuất; vùng nội dung
   đổi trang theo ViewModel (DataTemplate). Bắt đầu ở trang Đăng nhập; đăng nhập xong → trang chính; Đăng xuất → về Đăng nhập.
2. Đăng nhập: thiếu tên / mật khẩu → báo lỗi, không gọi dịch vụ; sai → báo lỗi; đang gửi → nút khoá (không gửi trùng);
   không liên lạc được Server → báo lỗi riêng. Mật khẩu không ghi log, xoá khỏi ViewModel khi đăng nhập thành công.
3. Đổi VI / EN lúc chạy: mọi chữ trên màn hình đổi ngay, kể cả thông báo lỗi đang hiện.
4. Trạng thái Server: hỏi `/health/live` qua `Client.Sdk` mỗi 5 s; "Mất kết nối" chỉ sau **2 lần lỗi liên tiếp** (một lần hụt không đổi trạng thái).
5. Bắt lỗi toàn cục (S1.6): `DispatcherUnhandledException`, `AppDomain.UnhandledException`, `TaskScheduler.UnobservedTaskException`
   → ghi log + thông báo song ngữ; lỗi trên luồng UI không làm tắt app.
6. Log tệp UTF-8 `%LocalAppData%\CMSAlarmNext\logs\desktop-yyyyMMdd.log` (ghi đè được bằng `Logging:Directory`); không thêm gói.
7. Test ViewModel (không cần WPF); `.\build.ps1 -SkipWeb -SkipMobile` xanh (gồm kiểm khoá VI/EN); mở / đăng nhập giả / đổi ngôn ngữ / đóng app sạch.

## Được sửa — CHỈ các tệp này
- `src/Clients/CmsAlarmNext.Desktop.Presentation/**`, `src/Clients/CmsAlarmNext.Desktop/**` (kể cả `Strings*.resx`, `appsettings*.json`, `Properties/launchSettings.json`)
- `tests/CmsAlarmNext.Desktop.Presentation.Tests/**` (csproj thêm `Microsoft.Extensions.TimeProvider.Testing` — gói đã có trong `Directory.Packages.props`)
- `docs/tasks/G1-B4-wpf-nen.md` — chỉ ghi Kết quả và trạng thái.

## Không được
- Tham chiếu Core / Infrastructure / Server / DeviceGateway; WPF trong `Desktop.Presentation`. Thêm gói NuGet. Sửa `Client.Sdk` (chờ sinh từ OpenAPI ở G1-A2).
- Dịch vụ đăng nhập giả bật mặc định. Commit ngoài `lane/b`, push.

## Bẫy liên quan
- Gotcha 3: luật "Presentation không tham chiếu WPF" kiểm theo assembly.
- 401/403 không đồng nghĩa hết phiên (quy tắc chung) — áp khi có API thật (G1-A6).
- `Host.CreateDefaultBuilder` lấy content root theo thư mục hiện tại → đặt `UseContentRoot(AppContext.BaseDirectory)` để đọc `appsettings.json`.

## Tự kiểm
- `.\build.ps1 -SkipWeb -SkipMobile`; chạy `Desktop` với `DOTNET_ENVIRONMENT=Development`, đóng bằng `CloseMainWindow`, kiểm mã thoát + log không có lỗi.

## Kết quả — người triển khai ghi
- Tệp đã sửa:
  - `Desktop.Presentation`: `MainViewModel` (shell: trang hiện tại, người dùng, đổi ngôn ngữ, đăng xuất; `ClientOptions`), `LoginViewModel`,
    `HomeViewModel`, `ServerStatusViewModel`, `IAuthenticationService.cs` (+ `LoginResult`, `UserSession`, `IServerHealthProbe`),
    `ILocalizer` (thêm `Language`, `SetLanguage`, `INotifyPropertyChanged`).
  - `Desktop`: `App.xaml.cs` (host, DI, `UseContentRoot`, log tệp, bắt lỗi toàn cục, theo dõi Server), `MainWindow.xaml`, `Views/LoginView`,
    `Views/HomeView`, `Services/ResxLocalizer` (đổi VI/EN lúc chạy), `Services/AuthenticationServices` (giả + mặc định từ chối),
    `Services/ServerHealthProbe`, `Services/FileLogger`, `Services/GlobalExceptionHandler`, `appsettings.json`, `appsettings.Development.json`,
    `Properties/launchSettings.json` (profile `Dev`), csproj (chép `appsettings*.json`), `Strings*.resx` (+16 khoá VI/EN).
  - Test: `LoginViewModelTests`, `ServerStatusViewModelTests`, `MainViewModelTests` (viết lại theo shell mới), `Fakes.cs`; csproj thêm `TimeProvider.Testing`.
- Đã kiểm / kết quả:
  - `.\build.ps1 -SkipWeb -SkipMobile` xanh: khoá VI/EN khớp, 0 warning, test 99/99 (Presentation 20).
  - Chạy app thật (UI Automation, `DOTNET_ENVIRONMENT=Development`, Server không chạy): mở app → trang Đăng nhập tiếng Việt + cảnh báo chế độ thử;
    bấm Đăng nhập khi trống → "Nhập tên đăng nhập và mật khẩu."; bấm EN → mọi chữ đổi sang tiếng Anh **kể cả thông báo lỗi đang hiện**;
    đăng nhập giả `trucban1` → "Welcome, trucban1", nút Sign out; bấm VI → đổi lại; Đăng xuất → về trang Đăng nhập; sau ~7 s → "Server: mất kết nối";
    đóng cửa sổ → mã thoát 0.
  - Chế độ mặc định (không Development): không có cảnh báo chế độ thử, đăng nhập → "Server chưa hỗ trợ đăng nhập." — không có đường vào ngầm.
  - Log UTF-8 đúng dấu, có dòng khởi động / đóng, cảnh báo đăng nhập giả; không ghi mật khẩu.
- Chưa kiểm / lý do:
  - "Server: đã kết nối" với Server thật đang chạy — chưa chạy Server cùng lúc (test ViewModel đã bao chuyển Online/Offline).
  - Hộp thoại lỗi toàn cục: chưa cố tình gây lỗi trong app thật (chỉ kiểm biên dịch + đăng ký handler).
  - Không lưu lựa chọn ngôn ngữ giữa các lần chạy (mặc định tiếng Việt) — để phiếu sau nếu cần.
  - Lần chạy thử đầu truyền `--Logging:Directory` chứa dấu cách qua `Start-Process` nên bị tách → app tạo thư mục **`D:\My\`** (chỉ chứa log thử).
    Lệnh xoá bị chặn bởi kiểm tra an toàn — chủ dự án xoá tay `D:\My\`.
- Commit: `035d6c4` trên `lane/b`.

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
