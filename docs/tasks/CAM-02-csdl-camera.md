# CAM-02 — CSDL camera: migration, nơi lưu, xoá site còn camera — 2026-11-24

Trạng thái: Chờ kiểm tra (chủ dự án duyệt kế hoạch 2026-11-24; Claude làm xong cùng ngày, commit `27d0b5c` — còn test tích hợp PostgreSQL chủ dự án tự chạy)
Loại: CSDL
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-camera.md` mục 4 (CSDL), phiếu `CAM-01`, `DB-02`.

## Bối cảnh
Lưu `vms_servers`, `cameras`; nối với danh mục site đã có.

## Yêu cầu / tiêu chí nghiệm thu
1. Migration `Cameras` (Up + Down): hai bảng, CHECK theo loại, unique partial (`stream_key`, `host_normalized + api_port`) `WHERE NOT deleted`, FK site / máy chủ RESTRICT.
2. `EfCameraStore`: nạp toàn bộ; lưu một thay đổi trong một giao dịch kèm `audit_log`; `revision` cũ ⇒ `ModifiedElsewhere`; unique / FK (23503, 23001) ⇒ lỗi nghiệp vụ.
3. Xoá site còn camera (kể cả xoá mềm) ⇒ `SiteNotEmpty` ở chế độ CSDL và `--no-db`; chữ lỗi nêu cả camera; hộp Quản lý site đếm camera.
4. Test Down / Up của `Devices` không còn giả định là migration cuối.

## Được sửa — CHỈ các tệp này
- `src/Server/CmsAlarmNext.Infrastructure/Media/*` (mới), `Database/CmsDbContext.cs`, `Migrations/*`
- `src/Server/CmsAlarmNext.Server/Devices/EfDeviceStore.cs`, `Demo/DemoDeviceCatalog.cs` (hàm `siteInUse`)
- `src/Server/CmsAlarmNext.Server.Ui/Pages/SiteManagerDialog.cs`, `DevicesPage.cs` (đếm camera), resx VI / EN
- `tests/CmsAlarmNext.Infrastructure.Tests/*`, `tests/CmsAlarmNext.Server.Ui.Tests/*`
- docs/tasks/CAM-02-csdl-camera.md — người triển khai chỉ ghi Kết quả và trạng thái.

## Không được
- Sửa ngoài danh sách (cần thì ghi vào phiếu, báo chủ dự án); thêm gói NuGet; kết nối VMS Pro / camera / PostgreSQL thật khi chưa được phép; commit khi chưa yêu cầu; push.

## Bẫy liên quan
- `siteInUse` đọc snapshot, không giữ khoá (tránh đảo thứ tự khoá).
- Test tích hợp xoá sạch `cmsnext_test_*` — hỏi trước khi chạy.
- Tệp `.cs` / `.md` CRLF, `.resx` CRLF + BOM (Write tạo LF ⇒ đổi); không `sed -i` trên tệp CRLF. Build `--artifacts-path` thư mục tạm (bản đang chạy khoá `bin`).

## Tự kiểm
- `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test CmsAlarmNext.sln`.
- Test tích hợp (khi được phép): Up / Down, unique, RESTRICT, nguyên khối, audit, revision.

## Kết quả — người triển khai ghi
- Commit: `27d0b5c` trên `main` (CAM-01…CAM-06 chung một commit).
- Tệp đã sửa:
  - Infrastructure: `Media/{CameraEntities, EfCameraStore}.cs` (mới), `Database/CmsDbContext.cs`, `Migrations/20261123173429_Cameras.cs` (+ `.Designer.cs`, snapshot — sinh bằng
    `dotnet ef migrations add Cameras`; Up: 2 bảng, 2 FK RESTRICT, 4 CHECK, 4 index; Down: xoá 2 bảng).
  - Server: `Devices/EfDeviceStore.cs` (đang xoá site thì mọi vi phạm khoá ngoại = `SiteNotEmpty`), `Demo/DemoDeviceCatalog.cs` (`SiteInUseElsewhere`).
  - Ui: resx VI / EN (chữ `DevIssue_SiteNotEmpty` nêu cả camera), chú thích trong `Data/Devices.cs`.
  - Core: `Media/Model/Camera.cs`, `Media/UseCases/CameraCatalogService.cs` — thêm giới hạn mật khẩu 128 ký tự (bản mã vừa cột, lỗi hiện đúng ô thay vì lỗi CSDL thô).
  - Test: `CameraStoreTests.cs` (mới: 16 ca không cần CSDL, 8 ca tích hợp), `DatabaseTests.cs` (danh sách bảng; Down / Up tham số hoá cho `Devices` và `Cameras`),
    `DeviceStoreCatalogTests.cs`, `SiteCatalogTests.cs`, `CameraCatalogServiceTests.cs`.
  - **Ngoài danh sách (cần, ghi lại để review):** `Infrastructure/Database/PostgresViolation.cs` (mới) — gom nhận diện 23505 / 23503 / 23001 dùng chung cho hai nơi lưu
    (trước nằm riêng trong `EfDeviceStore`, thêm ở DB-02); hai tệp Core ở trên; `Data/Devices.cs` chỉ sửa chú thích.
- Khác kế hoạch: không có cột `host_normalized` — `Host` đã chuẩn hoá chữ thường trong luật. **Hộp Quản lý site đếm camera chuyển sang CAM-05** (lúc đó
  `UiServices` mới có danh mục camera); chặn xoá đã có từ phiếu này.
- Đã kiểm / kết quả: build 0 cảnh báo; `dotnet test` 481/481 (Core 138, Infrastructure 109, Server.Ui 234) — **các test tích hợp tự bỏ qua**. Đã đọc SQL của migration
  (`dotnet ef migrations script`, không kết nối CSDL). Test `Migrations_match_the_model` bắt trường hợp sửa entity mà quên sinh migration.
- Chưa kiểm / lý do: test tích hợp PostgreSQL thật (CHECK, RESTRICT 23001, unique, Down / Up, nguyên khối, audit) — chủ dự án tự chạy (2026-11-24), **lần lượt** hai lệnh
  (cùng xoá sạch `cmsnext_test_a`): đặt `CMSNEXT_TEST_DBCONFIG` rồi `dotnet test tests\CmsAlarmNext.Infrastructure.Tests`; đặt `CMSNEXT_TEST_DEVICES_DBCONFIG` rồi
  `dotnet test tests\CmsAlarmNext.Server.Ui.Tests --filter EfDeviceStoreIntegrationTests`. Chưa cập nhật lược đồ `cmsnext`.

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
