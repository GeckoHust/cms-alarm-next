# GD-05h — Server chỉ có site Local (như server độc lập CMS cũ): sửa sau khi thử — 2026-12-04

Trạng thái: Chờ kiểm tra — chủ dự án yêu cầu thử 2026-12-04 rồi duyệt "Sửa 1–3"; Claude làm xong cùng ngày; commit `922636d`
Loại: Giao diện
Người triển khai: Claude
Người kiểm tra: Codex

## Bối cảnh
Thử giao diện khi server chỉ có site Local (mọi thiết bị / camera / bản đồ thuộc Local, không có site khác) — dữ liệu mẫu, không chạy Server với CSDL.

## Phát hiện và cách sửa
1. **Lỗi**: thẻ site cắt tỉ lệ khi từ 100 thiết bị ("111 / 1…"); EN "Disconnected:" bị cắt. ⇒ Hàng thanh kết nối: nhãn | thanh co giãn | tỉ lệ rộng theo chữ
   (thanh tự ngắn lại); nhãn EN đổi "Offline:".
2. Ô chọn site thừa khi chỉ có Local ("Tất cả site" = "Local"). ⇒ Danh mục site đã nạp và không có site nào ngoài Local ⇒ ẩn nhãn + ô chọn; có site thứ hai thì hiện lại.
   Đang chọn Local mà ô chọn bị ẩn ⇒ về "Tất cả" (không để các trang khoá ô lọc khi không còn cách bỏ chọn).
3. Bản đồ chung hiện "(Chung)" dù chỉ có một site. ⇒ Chỉ có Local (đã nạp) ⇒ nhóm bản đồ không gắn site mang tên Local ★; nhiều site ⇒ vẫn "(Chung)";
   chưa nạp ⇒ giữ "(Chung)".

## Tệp đã sửa
- `Server.Ui/Controls/SiteCard.cs`, `Shell/MainForm.cs`, `Pages/MapTreePanel.cs`, `Pages/MapPage.cs`, `Resources/Strings.en-US.resx` (`SiteCard_devicesLost`).
- Test mới: `tests/CmsAlarmNext.Server.Ui.Tests/LocalOnlyServerTests.cs` (4 test: chỉ Local VI + EN — ô chọn ẩn, mở Local ⇒ Tất cả, trang Thiết bị không khoá lọc,
  cây bản đồ tên Local, thêm site thứ hai ⇒ ô chọn hiện lại và "(Chung)"; tỉ lệ thẻ không cắt với 116 và 1 116 thiết bị).

## Kết quả
- `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test CmsAlarmNext.sln` đạt hết (Server.Ui 682), `--artifacts-path` riêng.
- Ảnh harness VI + EN: Tổng quan (không còn ô Site, tỉ lệ "111 / 116"), Bản đồ (nhóm "Local ★").
- Chưa kiểm: cửa sổ thật với CSDL (chủ dự án F5).

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
