# DB-02 — Lưu thiết bị, kênh, site vào CSDL — 2026-11-22

Trạng thái: Chờ kiểm tra (chủ dự án giao 2026-11-23 "Làm tiếp DB-02"; Claude làm xong cùng ngày, commit `6cb85c0` trên `main` — còn test tích hợp PostgreSQL chủ dự án chạy)
Loại: CSDL + danh mục thiết bị
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-csdl-nen.md`, `docs/Ke-hoach-giao-dien-server.md` mục 17, phiếu `GD-02f`, `DB-01`.

## Bối cảnh
CSDL mới chỉ có bảng tài khoản / nhật ký. Chủ dự án muốn nhập Excel thiết bị thật (xuất từ bản sao CMS cũ) vào CSDL để lấy dữ liệu test.
Chốt 2026-11-22: bảng theo đúng các trường trên giao diện; luật dùng chung `DemoDeviceCatalog`; site một cấp có sẵn `parent_id`.

## Yêu cầu / tiêu chí nghiệm thu
1. Migration `Devices` (Up + Down): bảng `sites`, `devices`, `device_channels` theo kế hoạch giao diện mục 17 (FK RESTRICT site, CASCADE kênh;
   unique tên site theo `(parent_id, name_normalized)` NULLS NOT DISTINCT; unique `(host, port, unit_id) WHERE NOT deleted`).
   `device_channels` **không có cột vùng** (GD-02g, chủ dự án chốt 2026-11-23): khoá `(device_id, kind, channel_index)`, tên, NO / NC.
2. `EfDeviceStore`: nạp toàn bộ; lưu một thay đổi trong **một giao dịch** kèm dòng `audit_log`; revision cũ ⇒ `ModifiedElsewhere`; vi phạm unique / FK
   đổi sang lỗi nghiệp vụ.
3. Danh mục thiết bị có store: chỉ công bố trạng thái mới **sau khi commit**; lỗi CSDL ⇒ bộ nhớ không đổi, báo lỗi. Không mô phỏng, trạng thái "Chưa rõ",
   kiểm tra kết nối trả "không xác định" (không mở socket).
4. Thao tác ghi kiểm quyền `devices.manage` (fail-closed).
5. Có CSDL ⇒ trang Thiết bị dùng CSDL; nạp lỗi ⇒ báo rõ, không rơi về dữ liệu mẫu. `--no-db` ⇒ mẫu; `--legacy-db` giữ nguyên.

## Được sửa — CHỈ các tệp này
- `src/Server/CmsAlarmNext.Infrastructure/Devices/*` (mới), `Database/CmsDbContext.cs`, `Migrations/*` (migration mới + snapshot)
- `src/Server/CmsAlarmNext.Server/Demo/DemoDeviceCatalog.cs`, `Demo/DemoEnvironment.cs`, `Program.cs`, `Devices/*` (mới, nếu cần cầu nối)
- `src/Server/CmsAlarmNext.Server.Ui/Data/Devices.cs` (chỉ thêm `DeviceIssue` nếu cần), resx VI / EN
- `tests/CmsAlarmNext.Infrastructure.Tests/*`, `tests/CmsAlarmNext.Server.Ui.Tests/*`
- docs/tasks/DB-02-thiet-bi-luu-csdl.md — người triển khai chỉ ghi Kết quả và trạng thái.

## Không được
- Chạy migration / ghi dữ liệu trên `cmsnext` của chủ dự án; đụng `monitoringdb`; mở kết nối ADAM; commit khi chưa yêu cầu; push.

## Bẫy liên quan
- Test tích hợp chỉ chạy trên CSDL `cmsnext_test_*` (`CMSNEXT_TEST_DB`) — test xoá sạch schema.
- `DatabaseSchemaGuard`: không ghi lược đồ vào CSDL của ứng dụng khác.
- Giao diện hỏi danh mục mỗi giây trên luồng UI — đọc phải trả ngay từ bộ nhớ.

## Tự kiểm
- `dotnet build`, `dotnet test`; test tích hợp với `CMSNEXT_TEST_DB` (Up / Down, ghi / đọc, revision, unique, nguyên khối, lỗi giữa chừng, audit, FK site).

## Kết quả — người triển khai ghi
- Tệp đã sửa:
  - Infrastructure: `Devices/DeviceEntities.cs` (mới: `SiteEntity`, `DeviceEntity`, `DeviceChannelEntity` + cấu hình), `Database/CmsDbContext.cs`,
    `Migrations/20261122172110_Devices.cs` (+ `.Designer.cs`, snapshot) — sinh bằng `dotnet ef migrations add Devices` (Up: 3 bảng, FK, unique,
    check `kind` / `contact` / `channel_index`; Down: xoá 3 bảng).
  - Server: `Devices/DeviceStore.cs` (mới: `IDeviceStore`, `DeviceCatalogState`, `DeviceChangeSet.Diff`, `DeviceAuditEntry`),
    `Devices/EfDeviceStore.cs` (mới), `Demo/DemoDeviceCatalog.cs` (chế độ CSDL: 12 thao tác ghi qua `PersistAsync`; nạp nền có thử lại 5 → 60 s + jitter;
    kiểm quyền `devices.manage`; kiểm tra kết nối trả "không rõ"), `Demo/DemoEnvironment.cs`, `Program.cs`.
  - Ui: `Data/Devices.cs` (lỗi `PermissionDenied`, `SourceUnavailable`), resx VI / EN (+3 khoá, 441 mỗi bộ).
  - **Ngoài danh sách (cần, ghi lại để review):** `Infrastructure/Audit/AuditLogEntity.cs` (`EfAuditLog.SourceName` internal → public, để nhật ký
    thiết bị ghi cùng giá trị `source`); `Server.Ui/Data/UiServices.cs` (`DeviceSourceWritable`) + `Shell/MainForm.cs` (nhãn đầu cửa sổ
    "Dữ liệu mẫu · Thiết bị: CSDL cmsnext" thay "(chỉ đọc)"); `tests/CmsAlarmNext.Infrastructure.Tests/DatabaseTests.cs` (danh sách bảng + test Down / Up).
  - Test mới: `DeviceStoreCatalogTests.cs` (10, nơi lưu giả), `EfDeviceStoreIntegrationTests.cs` (5, PostgreSQL thật).
- Cách ghi (chế độ CSDL): khoá ghi một thao tác một lúc → áp luật trong bộ nhớ → chụp trạng thái sau rồi trả bộ nhớ về trạng thái trước (người đọc không
  thấy thay đổi chưa lưu) → lưu phần khác biệt + dòng `audit_log` trong **một giao dịch** (sửa / xoá chỉ khi còn đúng `revision`) → commit xong mới
  công bố + ghi trang Nhật ký thao tác. Xung đột (nơi khác đã sửa, trùng địa chỉ / tên site, site còn thiết bị) ⇒ lỗi nghiệp vụ + đọc lại toàn bộ
  từ CSDL; lỗi hạ tầng ⇒ ném ra, bộ nhớ giữ nguyên.
- Đã kiểm / kết quả:
  - `dotnet build CmsAlarmNext.sln` 0 cảnh báo, 0 lỗi. `dotnet test CmsAlarmNext.sln`: 357/357 đạt (Core 59, Infrastructure 69, Server.Ui 229) —
    **các test tích hợp CSDL tự bỏ qua** (không có biến môi trường).
  - Migration sinh không cần CSDL; đã đọc lại Up / Down.
- Chưa kiểm / lý do:
  - **Test tích hợp PostgreSQL chưa chạy:** máy không có pgpass / `PGPASSWORD` / `dbconfig.json`, PostgreSQL đòi mật khẩu — Claude không nhập mật khẩu.
    Chủ dự án chạy (đặt `PGPASSWORD` trong cửa sổ của mình), **lần lượt** hai lệnh (cùng xoá schema `cmsnext_test_a`, không chạy song song):
    `$env:CMSNEXT_TEST_DB='Host=localhost;Database=cmsnext_test_a;Username=postgres'; dotnet test tests\CmsAlarmNext.Infrastructure.Tests`
    rồi `$env:CMSNEXT_TEST_DEVICES_DB='Host=localhost;Database=cmsnext_test_a;Username=postgres'; dotnet test tests\CmsAlarmNext.Server.Ui.Tests --filter EfDeviceStoreIntegrationTests`.
  - Chưa cập nhật lược đồ `cmsnext` (chủ dự án bấm "Cập nhật lược đồ" trong hộp Cấu hình CSDL) và chưa F5 nhập Excel thật.
  - Hai máy chủ cùng một CSDL: máy này **không tự thấy** thay đổi của máy kia cho tới khi ghi gặp xung đột (khi đó đọc lại) hoặc khởi động lại —
    CSDL vẫn chặn ghi đè nhờ `revision` / ràng buộc. Tự làm mới định kỳ: chưa làm (đề xuất khi có Device Gateway / API).

- **Sửa thêm (2026-11-24, bước 0 của kế hoạch camera — chủ dự án duyệt):** PostgreSQL 18 (máy dev 18.6) báo xoá dòng đang bị khoá ngoại `ON DELETE RESTRICT`
  tham chiếu bằng mã riêng **23001** (`restrict_violation`), bản trước 18 báo 23503. `EfDeviceStore.Constraint` chỉ bắt 23505 / 23503 ⇒ xoá site còn thiết bị mà máy này
  chưa thấy (nơi khác vừa gắn) sẽ ném lỗi thô thay vì `SiteNotEmpty`; test tích hợp `Database_constraints_catch_what_a_stale_instance_cannot_see` dự kiến đỏ trên PG 18
  (chưa chạy — suy từ thông báo lỗi có trong `postgres.exe` 18.6). Sửa: bắt thêm 23001, quy về 23503. Test mới
  `Deleting_a_referenced_site_is_a_foreign_key_violation_on_every_postgres_version` (23503 và 23001). Build 0 cảnh báo; `dotnet test` 359/359 (Core 59,
  Infrastructure 69, Server.Ui 231), test tích hợp CSDL vẫn tự bỏ qua.

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
