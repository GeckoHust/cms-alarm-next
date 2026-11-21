# CSDL nền PostgreSQL (G1-A1 rút gọn) — review code

## Vòng 1

- **Mốc code:** `main` HEAD `af081b4` (chỉ tài liệu). **Toàn bộ code chưa commit** (untracked). Phạm vi vòng này chỉ phần CSDL nền;
  GD-02 / bản sao CSDL cũ có review riêng ở `docs/reviews/2026-11-21-gd02-thiet-bi/`.
- **Kế hoạch:** `docs/Ke-hoach-csdl-nen.md` (chủ dự án duyệt 2026-11-21, kết quả ở mục 6). Đối chiếu: lộ trình mục 6 phiếu G1-A1, ADR 0003,
  `Cau-truc-Server-chi-tiet.md` (D2, D4, D7). Phần **cố ý chưa làm**: `/health/ready`, Serilog, ArchitectureTests, lệnh migrate trong Server / bộ cài.
- **Phạm vi và tệp chính:**
  - `src/Server/CmsAlarmNext.Infrastructure/CmsAlarmNext.Infrastructure.csproj`
  - `src/Server/CmsAlarmNext.Infrastructure/Database/DatabaseOptions.cs` (kiểm cấu hình, timeout, pool, CSDL bị cấm, cấm mật khẩu trong chuỗi)
  - `src/Server/CmsAlarmNext.Infrastructure/Database/CmsDbContext.cs` (+ `SystemInfo`)
  - `src/Server/CmsAlarmNext.Infrastructure/Database/DatabaseServiceCollectionExtensions.cs` (`AddCmsDatabase`, `Configure`, retry, `DesignTimeDbContextFactory`)
  - `src/Server/CmsAlarmNext.Infrastructure/Database/DatabaseHealthCheck.cs` (+ `DatabaseMigrator`)
  - `src/Server/CmsAlarmNext.Infrastructure/Migrations/*` (sinh bằng `dotnet ef`, không sửa tay)
  - `src/Server/CmsAlarmNext.Server/Database/DatabaseStatusMonitor.cs`, `Program.cs` (tham số `--db=`), `Demo/DemoServerStatusSource.cs`,
    `Demo/DemoEnvironment.cs`, `CmsAlarmNext.Server.csproj`
  - `Directory.Packages.props` (EF Core / Relational / Design 10.0.14, Npgsql EF 10.0.3), `dotnet-tools.json` (`dotnet-ef` 10.0.14), `CmsAlarmNext.sln`
  - Test: `tests/CmsAlarmNext.Infrastructure.Tests/` (`DatabaseTests.cs`), `tests/CmsAlarmNext.Server.Ui.Tests/DatabaseStatusMonitorTests.cs`
- **Tiêu chí nghiệm thu (kế hoạch mục 1, 4):** module dùng lại được khi có host; migration đầu chạy trên CSDL trống và chạy lại không lỗi;
  health Tốt / Cảnh báo (còn migration) / Lỗi / Chưa rõ, không ném lỗi, có giới hạn thời gian; thẻ CSDL ở Tổng quan hiện trạng thái thật với `--db`;
  mật khẩu không nằm trong repo / chuỗi kết nối; không bao giờ trỏ vào `monitoringdb` / `cmsalarm_next`.
- **Điểm cần soi:**
  1. "Chưa rõ" không bị coi là Tốt / Lỗi: phân loại ngoại lệ trong `DatabaseHealthCheck` (hết giờ kết nối, `NpgsqlException` có `InnerException` khác,
     `PostgresException` như sai mật khẩu 28P01 / CSDL không tồn tại 3D000 — nên là Lỗi), ngoại lệ không bắt được có lọt ra vòng `DatabaseStatusMonitor` không.
  2. Timeout: `CancelAfter` + `Timeout` của chuỗi kết nối + `GetPendingMigrationsAsync` (EF có tôn trọng token không); kiểm treo có chặn vòng 10 s không.
  3. `DatabaseStatusMonitor`: an toàn luồng (`Volatile` trên record, `_lastState` ghi từ luồng nền), `Dispose` khi đang kiểm, `PeriodicTimer` +
     huỷ, bắt lỗi trong vòng; giao diện đọc mỗi giây không chạm CSDL.
  4. `DatabaseOptions`: lách danh sách CSDL bị cấm (khoảng trắng, hoa thường, tham số khác như `Search Path`, `Options`), `Password` rỗng / `Passfile`,
     kẹp timeout / pool; `Endpoint` không lộ thông tin đăng nhập.
  5. Retry: `EnableRetryOnFailure` với `MigrateAsync` / giao dịch người dùng; không thử lại vô hạn; health tắt retry.
  6. Migration: tên bảng `__ef_migrations_history`, khoá chính, kiểu `timestamptz`, Down; `DatabaseMigrator` chạy đồng thời hai nơi (khoá migration của EF 10),
     hàng `schema_created_at` ghi đua.
  7. Phụ thuộc: Infrastructure không tham chiếu WinForms / Ui; ghim Relational 10.0.14 có lệch với Npgsql EF 10.0.3 lúc chạy không; gói `Design`
     `PrivateAssets=all` không đi theo exe.
  8. Test tích hợp xoá schema `public`: chặn tên CSDL (`cmsnext_test_*`) có đủ an toàn; test không chạy song song.
- **Ngoài phạm vi / không báo lại:** các mục đã ghi "để sau" ở kế hoạch mục 1 và 6; quyết định chủ dự án đã chốt (CSDL `cmsnext`, bản rút gọn,
  mật khẩu qua pgpass / `PGPASSWORD`).
- **Kiểm chứng đã có:** `dotnet build CmsAlarmNext.sln` xanh (TreatWarningsAsErrors); `dotnet test`: Infrastructure 11/11, Server.Ui 101/101;
  tích hợp đã chạy thật trên `cmsnext_test_a` (đặt `CMSNEXT_TEST_DB` + mật khẩu); đã tạo `cmsnext`, `cmsnext_test_a` và migrate `cmsnext` bằng `dotnet ef`.
  Chưa thử PostgreSQL bị tắt thật (service dùng chung với VMS) — thay bằng sai cổng. Chưa F5 thẻ CSDL.
- **Môi trường chạy an toàn cho Codex:** được chạy `dotnet build` / `dotnet test` **không** đặt `CMSNEXT_TEST_DB` (test tích hợp tự bỏ qua; test sai cổng
  chỉ mở kết nối tới `127.0.0.1:1`). **Không** kết nối PostgreSQL thật, không chạy `dotnet ef database update`, không tạo / xoá CSDL, không tắt service,
  không sửa mã nguồn / kế hoạch, không commit.

## Vòng 2

- **Mốc mới:** vẫn HEAD `af081b4`, code chưa commit. Đã sửa C1.1 và Q1 theo ledger (chủ dự án duyệt 2026-11-21); Q2 để sau.
- **Tệp đổi:** `src/Server/CmsAlarmNext.Infrastructure/Database/DatabaseHealthCheck.cs` (`DatabaseMigrator`),
  `Database/DatabaseOptions.cs` (MinPoolSize), `src/Server/CmsAlarmNext.Server/Database/DatabaseStatusMonitor.cs`,
  `tests/CmsAlarmNext.Infrastructure.Tests/DatabaseTests.cs`, `tests/CmsAlarmNext.Server.Ui.Tests/DatabaseStatusMonitorTests.cs`.
- **Phạm vi xác nhận:** C1.1 (câu `ON CONFLICT` đúng cú pháp / tham số hoá, kiểu `timestamptz` của tham số, chạy sau `MigrateAsync` có retry),
  Q1 (bộ lọc `catch` không nuốt huỷ khi dừng; `_lastState` / log khi chuyển Unknown; hàm khởi tạo nội bộ không lộ ra ngoài).
  Không mở lại phần khác.
- **Môi trường:** như vòng 1 (không đặt `CMSNEXT_TEST_DB`, không kết nối PostgreSQL thật).

