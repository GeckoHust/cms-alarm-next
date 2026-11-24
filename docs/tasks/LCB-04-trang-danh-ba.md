# LCB-04 — Trang Thông báo: tab Danh bạ — 2026-11-24

Trạng thái: Chờ kiểm tra (chủ dự án "triển khai tiếp" 2026-11-24, theo kế hoạch đã duyệt; Claude làm xong cùng ngày)
Loại: Giao diện
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-luat-canh-bao.md` mục 3.7, 3.8, 6 (L7); phiếu LCB-01, LCB-03 (Kết quả); mẫu: `CamerasPage`, `VmsServersPanel`, `CameraDialogs`, `DeviceDialogBase`.

## Bối cảnh
Trang Thông báo đang là trang khung. Phiếu này thay bằng trang thật có tab Danh bạ (dùng `ContactCatalogService` của LCB-01, nơi lưu LCB-03); tab Email / SMS / Zalo ghi "sẽ làm".
Người nhận là nguồn cho tab Người nhận của hộp luật (LCB-05). Không gửi gì.

## Yêu cầu / tiêu chí nghiệm thu
1. Tab Danh bạ: lưới STT, tên, điện thoại, email, Zalo ID, số luật đang dùng, trạng thái, ghi chú; chip Tất cả / Đang bật / Đã tắt có số đếm; ô tìm; "Hiện đã xoá"; sắp theo tên / số luật / trạng thái; menu chuột phải;
   phím tắt như trang Camera (Ctrl+N, F2, Delete, Ctrl+F). Trang chỉ đọc lại khi số phiên bản đổi; giữ dòng đang chọn.
2. Thêm / sửa (hộp một cột theo `FormGrid`), bật / tắt nhiều người, xoá (xoá mềm, có "Tắt thay vì xoá"), khôi phục. Mọi thao tác cần đăng nhập và quyền `notifications.manage`; kiểm lại trước khi ghi (phiên có thể hết khi hộp đang mở).
3. Người đang dùng trong luật: báo trước số luật, không mở hộp xoá (lõi cũng từ chối). Chưa biết số luật ⇒ hiện "?", không cho xoá, không coi là 0.
4. **Dữ liệu cá nhân (L7):** chưa đăng nhập, hoặc đăng nhập mà không có `notifications.manage` ⇒ số, email, Zalo ID bị che (`09•••••123`), không sắp theo các cột này, và ô tìm **không** tìm trong dữ liệu bị che
   (nếu không thì dò được từng số). Đăng nhập / đăng xuất ⇒ lưới đổi ngay. Không ghi số / email / Zalo ID vào log, nhật ký, báo lỗi.
5. Chưa nạp được danh bạ ⇒ báo ở dòng trạng thái, không cho ghi.
6. `--no-db` có vài người nhận mẫu (số / email giả rõ ràng); `--legacy-db` không có.
7. VI / EN đủ khoá, không khoá thô, nút có icon.

## Được sửa — CHỈ các tệp này
- Mới: `Server.Ui/Data/Contacts.cs`, `Server.Ui/Localization/ContactFormat.cs`, `Server.Ui/Pages/{NotificationsPage, ContactsPanel, ContactDialogs}.cs`; `Server/Notification/ContactCatalog.cs`, `Server/Demo/DemoContacts.cs`; test `Server.Ui.Tests/ContactsPageTests.cs`
- Sửa: `Server.Ui/Data/UiServices.cs`, `Server.Ui/Security/UiOperation.cs`, `Server.Ui/Shell/PageCatalog.cs`, `Server.Ui/Resources/Strings.resx` + `Strings.en-US.resx` (chỉ **thêm khoá ở cuối tệp**), `Server/Demo/DemoEnvironment.cs`,
  `Server/Demo/README.md`, `Server/EventAlarm/AlarmCatalogs.cs` (nhận nơi lưu bộ nhớ có sẵn dữ liệu)
- `docs/Ke-hoach-luat-canh-bao.md` — chỉ dòng trạng thái; phiếu này — Kết quả và trạng thái.

## Không được
- Sửa ngoài danh sách. Hai tệp `Strings*.resx` đang có thay đổi CAM-05 chưa commit: **không đụng** các dòng đó, chỉ thêm khối khoá mới ở cuối để tách commit được (`git add -p`).
- Thêm gói NuGet; commit khi chưa yêu cầu; push; gửi tin.

## Bẫy liên quan
- `Session.Changed` phải huỷ đăng ký khi trang bị huỷ.
- Nút tắt trên nền tối gần như mất chữ: chỉ tắt khi đang bận, chọn sai thì báo ở dòng trạng thái.
- Chữ ở cột bị che không được lộ qua ô tìm, sắp xếp, tooltip, Ctrl+C.
- Chụp thử giao diện: chạy harness ngoài repo, không chạy app thật khi chủ dự án đang mở; trả ngôn ngữ về như cũ.
- Tệp CRLF; `Strings*.resx` giữ BOM / kiểu xuống dòng sẵn có.

## Tự kiểm
- `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test CmsAlarmNext.sln`; phá thử điều kiện chính.
- Ảnh trang và hộp thoại ở VI và EN.

## Kết quả — người triển khai ghi
- Commit: xem dòng cuối mục này, nhánh `main`.
- Tệp đã sửa: đúng danh sách trên. `Strings*.resx` chỉ thêm 60 khoá ở cuối tệp, không đụng dòng CAM-05.
- Quyết định nhỏ khi làm:
  - Che số / email / Zalo ID với **cả người đã đăng nhập mà không có `notifications.manage`** (L7 chỉ nói lúc chưa đăng nhập) — không rõ quyền thì che.
  - Số dấu che cố định (không lộ độ dài); email giữ chữ đầu và tên miền; chuỗi quá ngắn che hết.
  - Ba cột dữ liệu cá nhân không sắp xếp được kể cả khi được xem.
  - Lỗi của lệnh không có hộp thoại (bật / tắt, xoá, khôi phục) hiện ở dòng trạng thái, rê chuột xem đủ.
  - Không có nhớ cột / sắp xếp cho tab này (danh sách ngắn); không có Excel.
- Đã kiểm / kết quả: build cả solution 0 cảnh báo; `dotnet test` xanh (Core 373, Infrastructure 197, Server.Ui 442). Phá thử 53 chỗ ngoài repo: 46 đỏ ngay, 7 lọt vì thiếu ca test — đã bổ sung, chạy lại cả 7 đỏ.
  Ảnh harness (ẩn, không chạy app thật) trang và ba hộp thoại ở VI và EN; qua ảnh sửa hai lỗi: đếm "6 / 5 người" khi hiện cả người đã xoá, dòng lệch 1 px.
- Chưa kiểm / lý do: chưa F5 trên CSDL thật (cần "Cập nhật lược đồ"); chữ mờ trong ô tìm không hiện trên ảnh harness (kiểm bằng test). Codex chưa review.
- Ghi nhận: dòng đếm ở trang Camera cũng ra kiểu "6 / 5" khi hiện camera đã xoá, và dòng lưới tạo trước lúc tính chiều cao lệch 1 px — ngoài phạm vi, chưa sửa. Khoá `Planned_Notifications` không còn dùng.

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
