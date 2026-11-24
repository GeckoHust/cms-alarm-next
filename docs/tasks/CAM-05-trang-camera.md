# CAM-05 — Trang Camera — 2026-11-24

Trạng thái: Chờ chủ dự án F5 (2026-11-24: xong mã + test, commit `27d0b5c`)
Loại: Giao diện
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-camera.md` mục 4 (Giao diện).

## Bối cảnh
Thay trang khung GD-04. Trạng thái tạm hiện Chưa rõ tới CAM-06.

## Yêu cầu / tiêu chí nghiệm thu
1. Tab Camera, Máy chủ VMS Pro, VMS Core theo kế hoạch mục 4; hộp Thêm / Sửa theo Loại camera (VMS Pro: máy chủ đã lưu + [+], ô Kênh có tìm).
2. Thêm nhiều kênh từ VMS Pro; sửa hàng loạt (site, bật / tắt, tài khoản / mật khẩu); xoá mềm / khôi phục; chọn cột, lưu sở thích.
3. `cameras.manage` cho mọi thao tác ghi; `--no-db` / `--legacy-db`: camera mẫu, không mở socket, không chạy Core.
4. Chữ VI + EN đủ; dừng cho chủ dự án F5.

## Được sửa — CHỈ các tệp này
- `src/Server/CmsAlarmNext.Server.Ui/**` (Data/Cameras.cs, Pages/Camera*, Shell, Security, Preferences, resx)
- `src/Server/CmsAlarmNext.Server/Media/*`, `Demo/*`, `Program.cs`, `Properties/launchSettings.json`
- `tests/CmsAlarmNext.Server.Ui.Tests/*`
- docs/tasks/CAM-05-trang-camera.md — người triển khai chỉ ghi Kết quả và trạng thái.

## Không được
- Sửa ngoài danh sách (cần thì ghi vào phiếu, báo chủ dự án); thêm gói NuGet; kết nối VMS Pro / camera / PostgreSQL thật khi chưa được phép; commit khi chưa yêu cầu; push.

## Bẫy liên quan
- `Op_*` trong resx và `UiOperation.All` phải đi cùng nhau.
- `UiPreferences.Save` với phần Cameras null = giữ nguyên.
- Không dùng `Enabled = false` cho nút trên nền tối (chữ gần như mất).
- Tệp `.cs` / `.md` CRLF, `.resx` CRLF + BOM (Write tạo LF ⇒ đổi); không `sed -i` trên tệp CRLF. Build `--artifacts-path` thư mục tạm (bản đang chạy khoá `bin`).

## Tự kiểm
- `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test CmsAlarmNext.sln`.
- Ảnh harness VI và EN các tab và hộp thoại.

## Kết quả — người triển khai ghi
- Commit: `27d0b5c` trên `main` (CAM-01…CAM-06 chung một commit).
- Tệp đã sửa:
  - Ui (mới): `Data/Cameras.cs`, `Localization/CameraFormat.cs`, `Pages/{CamerasPage, CameraEditorDialog, CameraDialogs, VmsChannelControls, CameraPanels}.cs`.
  - Ui (sửa): `Data/UiServices.cs`, `Pages/{DeviceDialogs, SiteManagerDialog, DevicesPage}.cs`, `Preferences/UiPreferences.cs`, `Security/UiOperation.cs`, `Shell/{PageCatalog, MainForm}.cs`,
    `Resources/Strings*.resx` (thêm 204 khoá, bỏ `Planned_Cameras`, đổi `Site_DeleteBlocked`, `Header_DemoWithDatabaseDevices`).
  - Server (mới): `Media/{CameraCatalog, DirectCameraRuntime, MemoryCameraStore}.cs`, `Demo/DemoCameras.cs`; sửa `Demo/DemoEnvironment.cs`, `Demo/README.md`, `Program.cs`, `Properties/launchSettings.json`.
  - Test: `CameraCatalogTests`, `CamerasPageTests` (mới); `SiteCatalogTests`, `VmsCoreHostTests`, `CameraCatalogServiceTests` (Core).
- **Sửa ngoài danh sách (có lý do):**
  - `Core/Media/Model/CameraStatus.cs` (mới): kiểu trạng thái dùng chung cho trang và CAM-06; `Ports/IVmsProApi.cs` thêm `VmsProErrors.ToReason`.
  - `Core/Media/UseCases/CameraCatalogService.ResolveCameraPassword`: nút Kiểm tra dùng mật khẩu đã lưu **chỉ khi** máy, cổng, tài khoản không đổi — luật phải ở lõi.
  - `Server/Media/{VmsCoreHost, VmsCoreEnvironment}.cs`, `VmsCoreFault.OtherServer`: lúc nối vào `Program` thấy hai bản Server chạy cùng máy (thường gặp khi dev) sẽ dọn Core của nhau mãi,
    vì `KillLeftovers` chỉ xét đường dẫn exe. Nay phải giữ chỗ (đối tượng `Global\` có tên theo đường dẫn) trước khi dọn; bản thứ hai báo "Server khác đang giữ VMS Core".
- Khác thiết kế: danh sách kênh VMS Pro nằm ngay trong hộp (ô tìm + lưới, ● = kênh đang chọn) thay ô thả xuống — thấy được IP, trạng thái, "đã thêm" cùng lúc. Thêm menu chuột phải
  **Sao chép link xem (RTSP)** cho camera trực tiếp (không có tài khoản trong link) để thử VLC từ máy khác.
- Đã kiểm / kết quả: build 0 cảnh báo; `dotnet test` 685/685 (Core 181, Infrastructure 160, Server.Ui 344). Phá thử 16 chỗ: 15 chỗ test đỏ; chỗ còn lại (dựng lại danh sách khi chỉ trạng thái đổi)
  chờ CAM-06 mới có trạng thái đổi để thử. `RealVmsCoreTests` chạy lại sau khi thêm giữ chỗ: 11/11, không sót tiến trình. Ảnh harness VI và EN: 3 tab và 9 hộp thoại.
- Chưa kiểm / lý do (chủ dự án F5):
  1. Hộp Cấu hình CSDL ⇒ **Cập nhật lược đồ** (migration `Cameras`), mở lại: trang Camera trống, nhãn đầu cửa sổ ghi "Thiết bị, camera: CSDL cmsnext".
  2. Thêm máy chủ VMS Pro thật ⇒ Kiểm tra; thêm một camera loại VMS Pro; Thêm nhiều kênh.
  3. Camera trực tiếp thật (máy **không** chạy VMS Pro): Kiểm tra kết nối, tab VMS Core "Đang chạy", VLC máy khác mở link đã sao chép (hỏi tài khoản camera); mở cổng trên tường lửa.
  4. Máy có VMS Pro đang chạy: camera trực tiếp phải báo "máy đang chạy VMS Pro…", không ảnh hưởng VMS Pro.
  5. Trạng thái hiện Chưa rõ cho mọi camera trên CSDL — CAM-06 mới theo dõi.
- **Sửa sau F5 (2026-11-24, chủ dự án: "chưa thấy chức năng thêm kênh trong vms", duyệt "Sửa luôn"):** lệnh thêm nhiều kênh nằm trong menu Khác nên khó thấy, tab Máy chủ VMS Pro không có nút.
  Nay: tab Camera có nút **Thêm kênh VMS Pro…** trên thanh lệnh (bỏ khỏi menu Khác); tab Máy chủ VMS Pro có nút **Thêm kênh…** cho máy chủ đang chọn; thêm máy chủ mới xong thì hỏi thêm kênh
  ngay; thêm xong báo số camera và chọn sẵn các dòng vừa thêm. Không đổi luật. Test: `CamerasPageTests` (+4 ca); ảnh harness VI và EN. Toàn bộ 747/747 (Core 223, Infrastructure 160, Server.Ui 364).
- **Bỏ sau F5 (2026-11-24, chủ dự án: "bỏ thêm kênh trong giao diện này đi" — ảnh tab Máy chủ VMS Pro):** bỏ nút Thêm kênh… và câu hỏi "thêm kênh ngay?" sau khi thêm máy chủ ở tab này; thêm kênh chỉ còn ở
  tab Camera (nút **Thêm kênh VMS Pro…**, hoặc Thêm camera loại VMS Pro). Bỏ khoá chữ `Vms_AddChannels`, `Vms_AskAddChannels`. Toàn bộ 786/786 (Core 237, Infrastructure 160, Server.Ui 389). Commit `47f86ff`.
- Ghi nhận: chạy harness 5 lần thì 1 lần một số icon Font Awesome kiểu Regular hiện ô vuông (menu trái, Sửa, Xoá); 4 lần còn lại đúng. Cơ chế icon có từ GD-02d, chưa rõ nguyên nhân, chưa sửa.

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
