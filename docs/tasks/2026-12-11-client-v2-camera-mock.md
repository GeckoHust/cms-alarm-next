# Client V2 — Camera và Xem camera Mock — 2026-12-11
Trạng thái: Chờ kiểm tra. Chủ dự án đã duyệt triển khai hai màn Mock, bố cục 1/4/9/16 ô trong chat.
Người triển khai: Codex. Người kiểm tra: Claude; chủ dự án duyệt UI.

## Phạm vi được duyệt
- Hai menu Camera / Xem camera thuộc nhóm Vận hành; có launcher và workspace tab đóng được.
- Camera: danh mục giả, trạng thái kết nối, tìm camera/trạm và lọc theo trạm được cấp quyền.
- Xem camera: lưới 1/4/9/16, chọn ô, gán/xóa camera, mở camera từ danh mục; hình minh họa tĩnh gắn nhãn Mock.
- Giữ trạng thái trong tab đang mở. Chưa lưu cấu hình lưới qua lần đăng nhập mới.
- Không network, SDK media, camera thật, Server/DB/client cũ. Không commit/push.

## Tệp thuộc phạm vi
- Client.Presentation/Modules/Cameras/CameraViewModel.cs; Modules/Home/ClientViewModel.cs.
- Client.Services/Mock/MockCameraCatalog.cs, MockBackend.cs.
- Client/App.xaml.cs, Shell/MainWindow.xaml, Modules/Cameras/CameraView.xaml(.cs), Resources/Strings*.resx.
- tests/CMSAlarmNext.Client.Presentation.Tests/CameraTests.cs; Services.Tests/CameraCatalogTests.cs; Ui.Tests/PreviewTests.cs.
- docs/client-v2/TEST_REPORT.md, IMPLEMENTATION_STATUS.md; ảnh/manifest docs/ui-preview/client-v2/p1; khối V2 trong tiến độ và hồ sơ scope review.

## Tự kiểm
- Build project mới; chạy Presentation, Services, UI harness bằng Mock.
- Kiểm quyền rỗng fail-closed, quyền trạm, Unknown/Offline, tìm/lọc, các layout, gán/xóa/chuyển tab, dispose và localization.
- Xuất ảnh hai theme/hai ngôn ngữ; xem ảnh thực được render từ WPF. Không tự duyệt UI.

## Kết quả
- Đã triển khai trong đúng các tệp liệt kê; build 0 warning/error, Presentation 21/21, Services 11/11, UI 1/1 pass.
- Xuất thêm 20 ảnh Camera/viewer Dark/Light VI/EN và 2 ảnh 1366×768. Chi tiết/ảnh tại docs/client-v2/IMPLEMENTATION_STATUS.md và TEST_REPORT.md.
- Chưa kiểm UI tương tác thật/DPI/đa màn hình; chưa review Claude. Dừng chờ chủ dự án kiểm UI; không commit/push.

- Commit triển khai: 85a696c trên nhánh main, theo yêu cầu chủ dự án ngày 2026-12-11; chưa push. UI/review độc lập vẫn chờ kiểm tra.
