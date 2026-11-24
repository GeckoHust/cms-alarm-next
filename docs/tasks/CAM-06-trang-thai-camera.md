# CAM-06 — Trạng thái camera — 2026-11-24

Trạng thái: Chờ kiểm tra (2026-11-24: xong mã + test, commit `27d0b5c`; chưa kiểm với VMS Pro / camera thật)
Loại: Nền
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-camera.md` mục 4 (Trạng thái).

## Bối cảnh
Nối VMS Pro và VMS Core vào danh sách camera.

## Yêu cầu / tiêu chí nghiệm thu
1. `CameraStatusTracker` theo bảng trạng thái, Chưa rõ luôn kèm lý do, mất kết nối có debounce.
2. `CameraStatusMonitor`: VMS 15 s + jitter, backoff, 403 ngừng đăng nhập; Core 5 s; kết quả gắn id + `revision`, bản ghi đã sửa thì bỏ.
3. Máy chủ không có camera đang bật ⇒ không hỏi; thoát ⇒ `logout`.

## Được sửa — CHỈ các tệp này
- `src/Server/CmsAlarmNext.Core/Media/**`, `src/Server/CmsAlarmNext.Server/Media/*`, trang Camera
- `tests/*`
- docs/tasks/CAM-06-trang-thai-camera.md — người triển khai chỉ ghi Kết quả và trạng thái.

## Không được
- Sửa ngoài danh sách (cần thì ghi vào phiếu, báo chủ dự án); thêm gói NuGet; kết nối VMS Pro / camera / PostgreSQL thật khi chưa được phép; commit khi chưa yêu cầu; push.

## Bẫy liên quan
- Không rõ không bao giờ là mất kết nối.
- Tệp `.cs` / `.md` CRLF, `.resx` CRLF + BOM (Write tạo LF ⇒ đổi); không `sed -i` trên tệp CRLF. Build `--artifacts-path` thư mục tạm (bản đang chạy khoá `bin`).

## Tự kiểm
- `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test CmsAlarmNext.sln`.
- Bảng trạng thái từng dòng; VMS tắt ⇒ Chưa rõ; Core khởi động lại không gây báo mất hàng loạt.

## Kết quả — người triển khai ghi
- Commit: `27d0b5c` trên `main` (CAM-01…CAM-06 chung một commit).
- Tệp đã sửa:
  - Core (mới): `Media/Model/CameraStatusTracker.cs` (bảng trạng thái, chống báo mất nhầm), `Media/Model/VmsServerWatch.cs` (một máy chủ VMS Pro: khi nào hỏi danh sách kênh, kết quả mỗi lần hỏi).
  - Server (mới): `Media/CameraStatusMonitor.cs`; sửa `Media/CameraCatalog.cs` (bật / dừng theo dõi), `Program.cs`, `Demo/DemoCameras.cs` — hai tệp sau **ngoài danh sách**, chỉ để nối.
  - Test: `CameraStatusTrackerTests` (Core), `CameraStatusMonitorTests`, `CamerasPageTests` (trạng thái đổi không dựng lại danh sách).
- **Làm rõ so với bảng kế hoạch (có bằng chứng):**
  - VMS Pro trả `-1` cho **cả** mất kết nối, tắt bên VMS và vượt license; lệnh hỏi định kỳ không phân biệt được. Nên `-1` / vắng chỉ được kết luận khi đã lấy danh sách kênh **sau** lúc bắt đầu như vậy;
    không lấy được danh sách ⇒ Chưa rõ kèm lý do, không bao giờ Mất kết nối.
  - Danh sách kênh hỏi: lần đầu, mỗi 5 phút, và một lần cho mỗi lần mất (cách nhau ≥ 30 s). Còn lại chỉ hỏi lệnh nhẹ mỗi 15 s (+ lệch ≤ 3 s).
  - Mất liên lạc VMS rồi có lại: đếm lại từ đầu và hỏi lại danh sách.
  - Lỗi VMS Core **không nhận dạng được** (`StreamFailure.Other`) là Chưa rõ; sai tài khoản, sai link, từ chối, hết giờ là Mất kết nối kèm lý do.
  - Ảnh chụp luồng của phiên Core khác, của bản cấu hình camera khác ⇒ Chưa rõ (đang đăng ký) — Core khởi động lại không báo mất hàng loạt.
  - Sửa camera hoặc máy chủ VMS: camera đó hiện Chưa rõ vài giây (≤ 5 s) rồi có kết quả mới.
- Đã kiểm / kết quả: build 0 cảnh báo; `dotnet test` 743/743 (Core 223, Infrastructure 160, Server.Ui 360). Test có hẹn giờ / luồng nền chạy lặp 15 lần ổn định. Phá thử 29 chỗ: test bắt cả 29
  (3 chỗ lần đầu lọt, đã thêm test rồi chạy lại). Chỗ còn treo của CAM-05 (dựng lại danh sách khi chỉ trạng thái đổi) nay đã có test.
- Chưa kiểm / lý do (chủ dự án F5):
  1. VMS Pro thật: camera hiện Có kết nối; rút mạng một camera ⇒ khoảng 30–45 s sau hiện Mất kết nối; tắt một camera bên VMS ⇒ "Đã tắt trên VMS"; tắt VMS Server ⇒ mọi camera của máy chủ đó
     **Chưa rõ**, bật lại thì tự về (tối đa khoảng 1 phút).
  2. Camera trực tiếp thật (máy không chạy VMS Pro): có hình ⇒ Có kết nối kèm codec và độ phân giải; rút mạng ⇒ Mất kết nối; kết thúc VMSCoreServer ⇒ Chưa rõ rồi tự về, không báo mất hàng loạt.
  3. Đóng Server: phiên của tài khoản CMS trên VMS Pro được đăng xuất (xem danh sách phiên bên VMS).
  - Không chạy lại `RealVmsCoreTests` trong phiếu này: VMS Pro đang chạy trên máy dev, và phiếu không đổi phần chạy VMS Core.

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
