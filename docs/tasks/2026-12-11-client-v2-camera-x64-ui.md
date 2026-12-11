# Xem camera V2 theo CMS Alarm x64 — 2026-12-11
Trạng thái: Chờ kiểm tra. Chủ dự án đã duyệt phương án trong chat.
Người triển khai: Codex. Reviewer độc lập: Claude; chủ dự án duyệt UI.

## Phạm vi
- Cây Trạm → Camera có tìm/làm mới, kéo chỉnh chiều rộng; kéo camera vào ô, nhấp đúp camera gán vào ô chọn.
- Thanh chọn nhanh 1/4/9/16, đóng tất cả, toàn màn hình F11/Esc.
- Ô hình nền tối ở cả hai theme, header gọn có trạng thái và ×; zoom/restore bằng nhấp đúp, giữ nguyên lưới và các ô trống.
- Lưu/mở/lưu đè/đổi tên/xóa bố cục theo tài khoản cục bộ; kiểm lại quyền camera khi nạp.
- PTZ/chụp ảnh hiện vị trí như mẫu, vô hiệu hóa và ghi rõ Mock.
- Source CMS Alarm x64 chỉ đọc tham khảo, không chạy ứng dụng cũ/thiết bị/DB/network. Không commit/push.

## Tệp trong phạm vi
- Client.Presentation/Modules/Cameras/{CameraViewModel,CameraWorkspace,SavedCameraView}.cs; Modules/Home/ClientViewModel.cs.
- Client.Services/Settings/JsonCameraViewStore.cs; Client/App.xaml.cs.
- Client/Modules/Cameras/CameraViewerView.xaml(.cs); Shell/MainWindow.xaml(.cs); Resources/Strings*.resx.
- Tests Presentation/CameraTests.cs, Services/CameraCatalogTests.cs, Ui/PreviewTests.cs.
- Tài liệu kết quả/tiến độ/scope review, ảnh/manifest Client V2.

## Kết quả
- Build thành công: 0 warning, 0 error. Presentation 25/25; Services 12/12; UI 1/1. Tổng 38 pass.
- Ảnh 07-camera-viewer-* cập nhật theo giao diện mới; 08 là layout 1366×768; thêm 09-camera-fullscreen-* cho hai theme/hai locale. Đã kiểm ảnh Dark/Light và cửa sổ nhỏ.
- Test: zoom/restore chính xác, đóng ô, gán đúng ID và từ chối ID/ô ngoài quyền, cây theo filter, lưu/đọc/rename/delete, file lỗi/ghi lỗi, hạn chế trạm, tách tài khoản; harness kiểm trạng thái fullscreen và ẩn notification drawer.
- Chưa kiểm kéo thả bằng chuột thật, phím F11/Esc trên desktop, kéo splitter thực, DPI/đa màn hình; ảnh/test WPF không Show cửa sổ. Không video thật.
- Chưa có review Claude; UI chờ chủ dự án kiểm. Dừng tại phạm vi được duyệt.

- Commit triển khai: 85a696c trên nhánh main, theo yêu cầu chủ dự án ngày 2026-12-11; chưa push. UI/review độc lập vẫn chờ kiểm tra.
