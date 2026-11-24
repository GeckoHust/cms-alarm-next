# CAM-07 — Excel, vai trò Media ở Tổng quan, hồ sơ review — 2026-11-24

Trạng thái: Chờ giao (chủ dự án duyệt cả kế hoạch 2026-11-24 — làm lần lượt)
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
- Tệp đã sửa:
- Đã kiểm / kết quả:
- Chưa kiểm / lý do:

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
