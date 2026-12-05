# LOGIN-MODAL — Hộp đăng nhập WPF — 2026-12-05

Trạng thái: Chờ kiểm tra (commit `26b4074`; Claude đã review + sửa P3, chủ dự án đã xem F5)
Người triển khai: Codex
Người kiểm tra: Claude

## Phạm vi đã duyệt trong chat
- Chủ dự án chọn phương án 1: hộp thoại nổi trên cửa sổ chính, nội dung theo ảnh mẫu.
- X/Esc giữ cửa sổ chưa đăng nhập, có nút mở lại. Không tải trang nghiệp vụ trước xác thực.
- Khung máy chủ, cấu hình địa chỉ, mật khẩu hiện/ẩn, chọn VI/EN, nút cyan chỉ trong đăng nhập.
- Giữ quy tắc lưu địa chỉ sau đăng nhập thành công; không thêm tự động đăng nhập.

## Được sửa
- src/Clients/CmsAlarmNext.Desktop/Views/LoginView.xaml và .xaml.cs
- src/Clients/CmsAlarmNext.Desktop/Views/LoginWindow.xaml và .xaml.cs (mới)
- src/Clients/CmsAlarmNext.Desktop/MainWindow.xaml và .xaml.cs
- src/Clients/CmsAlarmNext.Desktop.Presentation/LoginViewModel.cs
- src/Clients/CmsAlarmNext.Desktop/Resources/Strings.resx và Strings.en-US.resx
- tests/CmsAlarmNext.Desktop.Presentation.Tests/LoginViewModelTests.cs
- Phiếu này, tiendotrienkhai.md.

## Bẫy / tự kiểm
- Không lưu/log mật khẩu; đóng hộp phải xóa mật khẩu. Chặn đóng khi đang gửi đăng nhập.
- Không đổi xác thực, không nối thiết bị, không sửa TB-17 đang chờ duyệt, không commit/push.
- Giữ CRLF/encoding; build ở artifacts riêng; test client, parity VI/EN.
- Kiểm giao diện VI/EN, focus, Enter, X/Esc, mở lại, đăng nhập/đăng xuất khi có môi trường UI thử an toàn.

## Kết quả
- Đã chuyển LoginView sang LoginWindow modal 480 × 650 DIP, CenterOwner, giới hạn chiều cao theo vùng làm việc và cuộn khi thiếu chỗ.
- X/Esc giữ shell chưa đăng nhập với nút mở lại; khi đang gửi chặn đóng. Đăng nhập thành công đóng modal, đăng xuất mở lại.
- Bố cục theo mẫu: tên app/khiên, khung máy chủ + chip Mô phỏng, cấu hình địa chỉ mở rộng ngay trong khung, mật khẩu hiện/ẩn, nút cyan, chọn ngôn ngữ.
- Cấu hình kết nối dùng vùng mở rộng thay hộp thứ hai; giữ kiểm tra địa chỉ và chỉ lưu sau đăng nhập thành công. Không đổi API/xác thực.
- Mật khẩu được xóa khỏi hai ô và VM khi đóng; bản rõ được xóa khi tắt hiện mật khẩu. Ngôn ngữ đổi và lưu ngay.
- Build client (qua project Preview tham chiếu Desktop) thành công 0 warning / 0 error; artifacts: .run/login-modal-artifacts.
- dotnet test tests/CmsAlarmNext.Desktop.Presentation.Tests/CmsAlarmNext.Desktop.Presentation.Tests.csproj --artifacts-path .run/login-modal-artifacts -m:1: 117/117 đạt, gồm parity resx và hai test ngôn ngữ mới.
- Harness .run/login-modal-preview/Preview.csproj dùng Application riêng, auth/probe/preferences trong bộ nhớ, không gọi App.OnStartup, không HTTP/thiết bị/cấu hình thật.
- Harness đạt: render VI/EN, hiện/ẩn mật khẩu và xóa bản rõ, chặn đóng khi IsBusy, đóng/mở lại, xóa mật khẩu khi đóng, đăng nhập chuyển trang/đóng modal, đăng xuất mở modal.
- Ảnh đã xem: .run/login-modal-artifacts/bin/Preview/debug/login-vi.png và login-en.png.
- git diff --check đạt. Không có build.ps1 trong repo nên không chạy ChecksOnly.
- Chưa kiểm: thao tác bàn phím Enter/Esc thực tế, IME, đa màn hình/DPI 125–200%, server thật. Harness đóng bằng Close() và gọi command, không thay thế kiểm bàn phím thật.
- Chưa chạy toàn solution vì chỉ thay client; chưa có review độc lập của Claude. Chưa commit/push.

## Kiểm tra — Claude (2026-12-05)
- Review vòng 1: `docs/reviews/2026-12-05-login-modal/` — 0 P0 / P1 / P2, 4 P3; chủ dự án duyệt theo đề xuất, Claude đã sửa (chi tiết `ledger.md`):
  Esc chỉ đóng hộp khi danh sách ngôn ngữ không tự xử lý; hai ô nhập cùng một kiểu; xoá 2 khoá resx thừa, định dạng lại hai XAML; xoá tệp tạm build.
- Sau sửa: build toàn solution 0 cảnh báo; test toàn solution đạt; harness Esc (có đối chứng cách cũ); app thật chế độ giả (UI Automation) đủ luồng
  mở / đóng / mở lại / đăng nhập / đăng xuất, mã thoát 0. Để sau: nút nền + banner DEMO đồng bộ toàn app (TB-17 Q1 / Q2), dịch vụ `ILoginDialog`.
- Chủ dự án đã xem F5 và yêu cầu commit: `26b4074` (nhánh `main`, chưa push).
