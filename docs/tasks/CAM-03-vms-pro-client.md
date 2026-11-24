# CAM-03 — Client VMS Pro và danh sách kênh — 2026-11-24

Trạng thái: Chờ kiểm tra (chủ dự án duyệt kế hoạch 2026-11-24; Claude làm xong cùng ngày, commit `27d0b5c`)
Loại: Tích hợp
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-camera.md` mục 3 (VMS Pro).

## Bối cảnh
Lấy danh sách kênh cho ô Kênh và hộp Thêm nhiều kênh; trạng thái dùng ở CAM-06.

## Yêu cầu / tiêu chí nghiệm thu
1. `VmsProApiClient`: đăng nhập, `get_camera_list`, `get_recording_status`, `logout`; `X-Client-Type: CmsAlarmNext`; không proxy, không redirect, timeout từng lệnh, giới hạn kích thước phản hồi.
2. 401 ⇒ đăng nhập lại đúng một lần; 403 / 503 / JSON hỏng / hết giờ phân biệt rõ; không đọc `LiveVideoUrl`; không ghi token / mật khẩu ra log.
3. Một phiên cho mỗi (máy chủ, tài khoản), dùng chung cho kiểm tra, danh sách kênh, trạng thái.
4. `VmsImportPlanner`: Mới · Đã thêm · Trùng IP camera trực tiếp · Không còn trên VMS; từ chối địa chỉ loopback.

## Được sửa — CHỈ các tệp này
- `src/Server/CmsAlarmNext.Core/Media/**` (cổng `IVmsProApi`, planner)
- `src/Server/CmsAlarmNext.Infrastructure/Media/VmsProApiClient.cs` (mới)
- `tests/CmsAlarmNext.Core.Tests/*`, `tests/CmsAlarmNext.Infrastructure.Tests/*`
- docs/tasks/CAM-03-vms-pro-client.md — người triển khai chỉ ghi Kết quả và trạng thái.

## Không được
- Sửa ngoài danh sách (cần thì ghi vào phiếu, báo chủ dự án); thêm gói NuGet; kết nối VMS Pro / camera / PostgreSQL thật khi chưa được phép; commit khi chưa yêu cầu; push.

## Bẫy liên quan
- VMS trả PascalCase, tài liệu ghi camelCase — đọc không phân biệt hoa / thường.
- `CurrentState`: -1 mất, 0 đang khởi động, 1 có, 2 ghi.
- Tệp `.cs` / `.md` CRLF, `.resx` CRLF + BOM (Write tạo LF ⇒ đổi); không `sed -i` trên tệp CRLF. Build `--artifacts-path` thư mục tạm (bản đang chạy khoá `bin`).

## Tự kiểm
- `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test CmsAlarmNext.sln`.
- HTTP giả: 403, 503, 401 một lần, 401 hai lần, JSON hỏng, phản hồi quá lớn, hết giờ.

## Kết quả — người triển khai ghi
- Commit: `27d0b5c` trên `main` (CAM-01…CAM-06 chung một commit).
- Tệp đã sửa:
  - Core: `Media/Model/{VmsProChannel, VmsChannelPlanner}.cs`, `Media/Ports/IVmsProApi.cs` (mới); `Media/UseCases/CameraCatalogService.cs` (`GetVmsCredential`,
    `ResolveVmsCredential` — mật khẩu đã lưu không bao giờ gửi tới địa chỉ khác).
  - Infrastructure: `Media/VmsProApiClient.cs` (mới).
  - Test: `VmsChannelPlannerTests`, `VmsProApiClientTests` (mới), `CameraCatalogServiceTests`.
- Khác phiếu: bộ phân loại kênh tên `VmsChannelPlanner`, nằm ở `Model/` (thuần). Chưa đọc link RTSP của VMS (`VmsRtspUrl_*`) vì đợt này không xem hình — thêm cùng phiếu xem hình.
- Quyết định nhỏ khi làm:
  - Phiên theo (máy chủ, cổng, tài khoản, **băm mật khẩu**): thử mật khẩu khác trong hộp Sửa không làm mất phiên đang dùng.
  - Hỏi định kỳ bị từ chối đăng nhập (403) thì ngừng 30 phút; người dùng bấm Kiểm tra / Lấy danh sách thì vẫn thử.
  - Phiên không dùng 10 phút tự đăng xuất; đóng chương trình đăng xuất mọi phiên (tối đa 3 s).
  - `Enable` = null coi là tắt (như VMS), thiếu trường coi là bật (VMS cũ).
- Đã kiểm / kết quả: build 0 cảnh báo; `dotnet test` 527/527 (Core 146, Infrastructure 147, Server.Ui 234; test tích hợp PostgreSQL tự bỏ qua). Test client chạy lặp 5 lần ổn
  định. Phá thử 9 chỗ: 8 chỗ test đỏ, 1 chỗ là thay đổi tương đương.
- Chưa kiểm / lý do: chưa gọi VMS Pro thật (chủ dự án F5 ở CAM-05). Thời gian chờ từng lệnh (10 / 8 / 20 s) là ước lượng.

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
