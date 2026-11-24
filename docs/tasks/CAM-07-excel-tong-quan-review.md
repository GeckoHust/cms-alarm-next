# CAM-07 — Excel, vai trò Media ở Tổng quan, hồ sơ review — 2026-11-24

Trạng thái: Chờ kiểm tra (2026-11-24: xong mã + test + hồ sơ review, commit `90d84ba`)
Loại: Giao diện + tài liệu
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-camera.md` mục 4, 5.

## Bối cảnh
Kết thúc đợt.

## Yêu cầu / tiêu chí nghiệm thu
1. Nhập / xuất Excel camera: xem trước, nguyên khối, không có mật khẩu.
2. Vai trò Media ở Tổng quan theo số liệu thật (Tắt khi chưa có camera).
3. `docs/reviews/2026-11-23-camera/{scope,ledger}.md` cho Codex.

## Được sửa — CHỈ các tệp này
- `src/Server/CmsAlarmNext.Server.Ui/Cameras/*`, trang Camera, `Demo/DemoServerStatusSource.cs`, `Demo/README.md`, resx
- `docs/reviews/2026-11-23-camera/*`
- `tests/CmsAlarmNext.Server.Ui.Tests/*`
- docs/tasks/CAM-07-excel-tong-quan-review.md — người triển khai chỉ ghi Kết quả và trạng thái.

## Không được
- Sửa ngoài danh sách (cần thì ghi vào phiếu, báo chủ dự án); thêm gói NuGet; kết nối VMS Pro / camera / PostgreSQL thật khi chưa được phép; commit khi chưa yêu cầu; push.

## Bẫy liên quan
- Không xuất mật khẩu, không xuất link có tài khoản.
- Tệp `.cs` / `.md` CRLF, `.resx` CRLF + BOM (Write tạo LF ⇒ đổi); không `sed -i` trên tệp CRLF. Build `--artifacts-path` thư mục tạm (bản đang chạy khoá `bin`).

## Tự kiểm
- `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test CmsAlarmNext.sln`.
- Excel VI / EN: xuất → nhập lại = không đổi.

## Kết quả — người triển khai ghi
- Commit: `90d84ba` trên `main`.
- Tệp đã sửa:
  - Ui: `Cameras/CameraWorkbook.cs`, `Pages/CameraImportDialog.cs` (mới); `Pages/CamerasPage.cs` (menu Khác: Nhập Excel, Xuất Excel), `Data/Cameras.cs`, `Security/UiOperation.cs`, resx (28 khoá).
  - Server: `Demo/DemoServerStatusSource.cs` (vai trò Media), `Media/CameraCatalog.cs` (`GetHealth`, nhập), `Demo/DemoEnvironment.cs` (nối).
  - Hồ sơ review: `docs/reviews/2026-11-23-camera/{scope,ledger}.md`.
  - Test: `CameraImportTests` (Core), `CameraWorkbookTests`, `CameraCatalogTests` (vai trò Media, quyền nhập).
- **Sửa ngoài danh sách (có lý do):**
  - `Core/Media/Model/CameraImport.cs`, `UseCases/CameraCatalogService.Import.cs` (mới) và `CameraProblems.cs` (`ValueInvalid`, trường `Enabled`): nhập vừa thêm vừa sửa trong **một** lần lưu, lõi chưa có lệnh
    này; luật không viết ở giao diện.
  - `Devices/DeviceWorkbook.CellText` từ `private` thành `internal` để dùng chung cách đọc ô.
  - `Server/Media/CameraCatalog.cs`, `Demo/DemoEnvironment.cs` (nối vai trò Media), `docs/Ke-hoach-camera.md` (một dòng tiến độ).
- **Cách nhập:** khớp camera đang có theo **luồng** (kênh VMS Pro, hoặc link luồng chính) — cột kết nối không đổi được camera đã có, loại khác mà cùng luồng thì báo lỗi. Cột không có trong tệp ⇒ giữ nguyên;
  ô trống ⇒ xoá giá trị. Máy chủ VMS: `địa chỉ:cổng`, địa chỉ, hoặc tên nếu chỉ có một — hai máy chủ cùng tên thì báo lỗi, không đoán. Site phải có sẵn (tạo site là quyền và giao dịch của danh mục thiết bị).
  Không xoá camera vắng trong tệp.
- **Mật khẩu:** tệp xuất không có mật khẩu, không có link kèm tài khoản; tệp nhập có cột Mật khẩu / Password thì **không đọc**; đổi tài khoản của camera đang có mật khẩu thì báo lỗi dòng đó.
- **Vai trò Media ở Tổng quan:** Chưa rõ khi chưa đọc được danh mục; Tắt khi chưa có camera đang bật; Lỗi khi VMS Core cần mà không chạy được; Cảnh báo khi có camera mất kết nối hoặc chưa rõ vì sự cố; chưa rõ tạm thời
  (vừa khởi động, đang đăng ký) không tính. `--no-db`: theo camera mẫu (hiện Cảnh báo vì có 2 camera mẫu mất kết nối).
- Đã kiểm / kết quả: build 0 cảnh báo; `dotnet test` 789/789 (Core 237, Infrastructure 160, Server.Ui 392). Xuất rồi nhập lại bằng VI và EN: mọi dòng Không đổi, không ghi gì. Phá thử 22 chỗ: test bắt cả 22.
  Test bắt được một lỗ hổng thật khi đang làm: link có mật khẩu **trong đường dẫn** lọt ra tệp xuất vì chỉ che `user:pass@` — nay link không đọc được theo luật thì bỏ trống. Ảnh hộp xem trước và thẻ Vai trò VI + EN.
- Chưa kiểm / lý do: mở / lưu bằng Excel thật, hộp chọn tệp, nhập trên CSDL `cmsnext` — chủ dự án F5.

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
