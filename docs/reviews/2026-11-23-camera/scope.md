# Module camera (CAM-01…CAM-07) — review code

## Vòng 1

- **Mốc code:** `main`. CAM-01…CAM-06: commit `27d0b5c` (so với `7bbfba7`: `git diff 7bbfba7 27d0b5c`). CAM-07: **chưa commit** lúc lập tệp này — xem
  `git diff 3c97ec6 -- src tests` cùng các tệp mới ở mục CAM-07 bên dưới (nếu đã commit thì mã nằm trong phiếu CAM-07). Commit `b8cd327` xen giữa chỉ sửa tài liệu
  liên kết server, không thuộc phạm vi.
- **Kế hoạch / phiếu:** `docs/Ke-hoach-camera.md` (chủ dự án duyệt 2026-11-24), `docs/tasks/CAM-01…07`. Tham chiếu: VMSPro HEAD `31a6634d` (`CameraController`, `MediaServer`),
  CMS cũ `cms_alarm_x64` (`CMS/Video/CoreMediaServer.cs`, `VideoRelay.cs`). Số đo Core thật: phiếu CAM-04 mục Kết quả.
- **Phạm vi và tệp chính:**
  - Lõi: `src/Server/CmsAlarmNext.Core/Media/**` — `CameraCatalogService` (+ `.Import`), `CameraRules`, `RtspUrls`, `ProxyRules`, `CoreHookRules`, `VmsChannelPlanner`,
    `CameraStatusTracker`, `VmsServerWatch`.
  - Hạ tầng: `Infrastructure/Media/{CameraEntities, EfCameraStore, VmsProApiClient, VmsCoreClient}.cs`, `Security/DevicePasswordCipher.cs`, `Database/PostgresViolation.cs`,
    migration `20261123173429_Cameras`.
  - Server: `Server/Media/{VmsCoreHost, VmsCoreEnvironment, VmsCoreConfig, VmsCoreHookServer, ChildProcessJob, DirectStreamManager, DirectCameraRuntime, CameraStatusMonitor,
    CameraCatalog, MediaConfigFile, MemoryCameraStore}.cs`, `Demo/DemoCameras.cs`, `Program.cs`.
  - Giao diện: `Server.Ui/Pages/{CamerasPage, CameraEditorDialog, CameraDialogs, VmsChannelControls, CameraPanels, CameraImportDialog}.cs`, `Cameras/CameraWorkbook.cs`,
    `Localization/CameraFormat.cs`, `Data/Cameras.cs`.
  - CAM-07: `Core/Media/Model/CameraImport.cs`, `Core/Media/UseCases/CameraCatalogService.Import.cs`, `Server.Ui/Cameras/CameraWorkbook.cs`, `Pages/CameraImportDialog.cs`,
    `CameraCatalog.GetHealth`, `DemoServerStatusSource`.
- **Tiêu chí nghiệm thu:** mục "Yêu cầu" của từng phiếu.
- **Điểm cần soi:**
  1. **Mật khẩu không đi sai chỗ.** Mật khẩu đã lưu chỉ dùng lại khi máy, cổng, tài khoản không đổi (`CanKeepPassword`, `ResolveCameraPassword`, `ResolveVmsCredential`, nhập Excel).
     Giải mã lỗi không được thành mật khẩu trống. Mật khẩu / link có tài khoản không có trong log, `ToString`, nhật ký thao tác, tệp Excel, giao diện. Có đường nào gửi mật khẩu cũ
     tới máy mới không (đổi loại camera, link phụ ở máy khác, sửa trong lúc đang kiểm tra)?
  2. **Không rõ ≠ mất.** `CameraStatusTracker`: VMS không trả lời, 403, 503, thiếu danh sách kênh, Core chết / khởi động lại / phiên khác, số liệu cũ, camera vừa sửa. Có tổ hợp nào
     ra Mất kết nối khi chưa có bằng chứng, hoặc giữ Có kết nối mãi khi đã mất không?
  3. **Sổ proxy** (`DirectStreamManager`, `ProxyRules`): camera bị tắt / xoá / sửa trong lúc lệnh thêm đang chạy, Core đổi phiên giữa chừng, kết quả "chưa rõ" sau 10 s. Có kịch bản
     luồng mồ côi (Core kéo mãi camera đã xoá) hoặc luồng không bao giờ được thêm lại không?
  4. **Tiến trình Core:** không giết tiến trình theo tên; không chạy cạnh VMS Pro; giữ chỗ giữa hai bản Server (`TryClaim`); Job Object; dừng sạch khi đóng Server và khi `Application.Restart`.
  5. **Hook** (`VmsCoreHookServer`): chỉ loopback, mã bí mật trong đường dẫn, camera lạ / tắt / không giải mã được ⇒ từ chối, chặn đẩy luồng; giới hạn kích thước và thời gian yêu cầu.
  6. **Ghi dữ liệu:** nguyên khối, `revision`, xoá mềm, khôi phục kênh VMS đã xoá, đọc lại sau xung đột / lỗi lưu chưa rõ, FK site và máy chủ (23503 / 23001), trùng luồng (unique
     partial theo `stream_key`). Nhập Excel: khớp theo luồng có thể cập nhật nhầm camera không; một dòng lỗi có lưu phần nào không.
  7. **Quyền:** `cameras.manage` kiểm lại ở lõi / cầu nối cho mọi thao tác ghi và mọi thao tác dùng mật khẩu đã lưu (kiểm tra, lấy danh sách kênh, đổi cổng, khởi động lại Core).
  8. **Luồng giao diện:** không chờ mạng / CSDL trên luồng giao diện; trả lời trễ của yêu cầu cũ bị bỏ; huỷ khi đóng hộp; `CamerasPage` không dựng lại danh sách mỗi nhịp.
  9. **VMS Pro:** một phiên mỗi máy chủ, 401 đăng nhập lại một lần, 403 ngừng tự đăng nhập; hỏi định kỳ không bao giờ là `userInitiated` (tránh khoá tài khoản VMS); đóng Server thì đăng xuất.
- **Không phải lỗi (đã chốt):** khoá `ENC1:` cố định trong mã như VMS Pro; VMS Pro chỉ có HTTP; một Core mỗi phiên Windows; Core không kiểm secret với lời gọi từ 127.0.0.1 (đo trên exe thật, không
  sửa được từ phía CMS); Core kéo liên tục cả luồng phụ; nhập Excel không tạo site (quyền và giao dịch khác) và không nhận tệp có cột mật khẩu; chưa có xem hình, PTZ, gắn camera ↔ vùng.
- **Kiểm chứng đã có / môi trường chạy an toàn:** build 0 cảnh báo; `dotnet test` 789/789 (Core 237, Infrastructure 160, Server.Ui 392). Phá thử từng phiếu (CAM-01…07) — số liệu trong phiếu.
  `RealVmsCoreTests` 11/11 trên Core thật (2026-11-24, VMS Pro tắt, loopback, nguồn RTSP giả). Ảnh giao diện VI + EN.
  **Chạy an toàn:** `--no-db` (không mở socket, không chạy Core) và toàn bộ test mặc định. **Không chạy** khi chưa hỏi chủ dự án: test PostgreSQL (`CMSNEXT_TEST_DBCONFIG`,
  `CMSNEXT_TEST_DEVICES_DBCONFIG` — xoá sạch `cmsnext_test_a`), `RealVmsCoreTests` (`CMSNEXT_TEST_VMSCORE` — phải tắt VMS Pro), profile có CSDL thật, VMS Pro / camera thật.
  **Chưa kiểm:** test tích hợp PostgreSQL, VMS Pro thật, camera thật, xem RTSP từ máy khác, tường lửa.
