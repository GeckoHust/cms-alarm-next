# HT-03 — Trang Hệ thống: tab Cơ sở dữ liệu — kết nối, sao lưu ngay / tự động / giữ N ngày — 2026-12-05

Trạng thái: Chờ giao (sau khi HT-01 đạt review; kế hoạch `docs/Ke-hoach-he-thong.md` đã duyệt 2026-12-05)
Loại: Tính năng + Giao diện
Người triển khai: Codex
Người kiểm tra: Claude

## Đọc trước
`AGENTS.md`, `CLAUDE.md` (Gotchas 5, 6; Quy tắc phụ thuộc; Quy ước), `docs/Ke-hoach-he-thong.md` (mục 4, **5.3**, 7, 8, 10 — nguồn chính),
phiếu `HT-01-khung-trang-he-thong.md` và mã HT-01 (lõi `Core/Settings`, `EfSystemSettingsStore`, `SystemSettingsCatalog`, `SystemPage`, `SystemOrganizationPanel`).
Mã mẫu (chỉ đọc): `Server.Ui/Pages/DatabaseConfigDialog.cs`, `Server.Ui/Data/DatabaseSetup.cs`, `Server.Ui/Data/ServerStatus.cs` (`DatabaseStatus`),
`Infrastructure/Database/DatabaseOptions.cs`, `Server/Media/VmsCoreHost*.cs` (chạy tiến trình con, Job Object), test dùng `FakeTimeProvider`
(`tests/CmsAlarmNext.Server.Ui.Tests/AlarmCatalogsTests.cs`).

## Bối cảnh
HT-01 đã có trang Hệ thống, lõi cấu hình (`system_info`, revision, quyền `system.manage`, nhật ký). Phiếu này làm **tab Cơ sở dữ liệu**: phần Kết nối (chỉ đọc + mở hộp
Cấu hình CSDL có sẵn), cấu hình sao lưu tự động, **Sao lưu ngay**, lịch tự động, giữ N ngày. **Không làm khôi phục CSDL.** Không cần migration.
Sao lưu chỉ **đọc** CSDL (`pg_dump`) và ghi tệp; bản sao lưu chứa băm mật khẩu ⇒ thư mục và mật khẩu CSDL phải được bảo vệ (kế hoạch mục 5.3, 10).

## Yêu cầu / tiêu chí nghiệm thu

### Lõi — `src/Server/CmsAlarmNext.Core/Settings/`
1. `Model/SystemSettings.cs`: `BackupSettings(bool Enabled, TimeOnly Time, string Folder, int KeepDays, string PgDumpPath)` + `Default`
   (`false`, 02:00, `""` = thư mục mặc định, 14, `""` = tự tìm); `SystemSettingsState` thêm `Versioned<BackupSettings> Backup`; issue mới
   (`BackupFolderInvalid`, `BackupKeepDaysOutOfRange`, `PgDumpPathInvalid`); `SettingsAuditActions`: `BackupSettingsUpdated = "settings_backup_updated"`,
   `BackupManual = "backup_manual"`, `BackupAuto = "backup_auto"`.
2. `Model/BackupSettingsRules.cs`: thư mục trống hoặc đường dẫn tuyệt đối (`Path.IsPathFullyQualified`, ổ cục bộ hoặc UNC), ≤ 240 ký tự, không ký tự cấm;
   giữ 1–365 ngày; `PgDumpPath` trống hoặc đường dẫn tuyệt đối có tên tệp `pg_dump.exe` (không phân biệt hoa thường).
3. `Model/BackupSchedule.cs` — **hàm thuần**, không đọc đồng hồ / ổ đĩa:
   - `IsDue(BackupSettings s, DateTimeOffset nowLocal, DateTimeOffset? lastSuccessLocal, int attemptsToday, DateTimeOffset? lastAttemptLocal)`:
     bật **và** `nowLocal` ≥ giờ hẹn hôm nay **và** không có bản thành công nào ≥ giờ hẹn hôm nay **và** `attemptsToday < 3` **và** lần thử trước cách ≥ 30 phút.
   - `NextRun(...)`: thời điểm tự động kế tiếp (để hiện trên tab); tắt ⇒ null.
   - `FileName(string database, DateTimeOffset nowLocal, Func<string, bool> exists)`: `cmsnext_<db>_<yyyyMMdd_HHmmss>.backup`, trùng ⇒ `_2`, `_3`…;
     tên CSDL chỉ giữ `[A-Za-z0-9_-]`, ký tự khác ⇒ `_`.
   - `SelectExpired(IReadOnlyList<(string Name, DateTimeOffset WrittenUtc)> files, string database, DateTimeOffset nowUtc, int keepDays)`:
     chỉ tên **khớp đúng mẫu của CSDL này** (`.backup` cũ hơn `keepDays`, `.partial` cũ hơn 1 ngày); **luôn giữ `.backup` mới nhất**; tên khác mẫu không bao giờ được chọn.
   - `BackupResult(BackupRunKind Kind, BackupOutcome Outcome, DateTimeOffset StartedAt, DateTimeOffset FinishedAt, string? FileName, long? SizeBytes, string? Error)`.
4. `Ports/BackupPorts.cs`: `IBackupRunner` (`Task<BackupRunOutcome> RunAsync(string targetFile, CancellationToken)` — tạo tệp `.backup` hoặc lỗi có lý do; `string Database`),
   `IBackupResultStore` (`LoadAsync` / `SaveAsync` kết quả gần nhất).
5. `UseCases/SystemSettingsService.cs`: `SaveBackupSettingsAsync(long expectedRevision, BackupSettings draft, CatalogActor actor, CancellationToken)` — cùng khuôn
   `SaveOrganizationAsync`; nhật ký chi tiết "bật / tắt, HH:mm, N ngày" (không ghi đường dẫn `pg_dump`).

### Hạ tầng — `src/Server/CmsAlarmNext.Infrastructure/Settings/`
6. `EfSystemSettingsStore.cs`: thêm khoá `settings.backup` (cùng cách khoá `settings.organization`; giá trị ngoài khoảng / hỏng ⇒ `Default` + `warning`).
   `EfBackupResultStore.cs` (mới): khoá `backup.last_result`, ghi đè không cần revision; lỗi ném cho nơi gọi.
7. `PgDumpBackupRunner.cs` (mới) cài `IBackupRunner` từ `DatabaseOptions` (lấy host, port, user, db, mật khẩu bằng `NpgsqlConnectionStringBuilder`):
   - Tìm `pg_dump.exe`: `PgDumpPath` (phải tồn tại) → không thì `%ProgramFiles%\PostgreSQL\<số>\bin\pg_dump.exe` số lớn nhất. Không thấy ⇒ lỗi "không tìm thấy pg_dump".
   - So phiên bản: số chính `pg_dump --version` ≥ số chính máy chủ (`SHOW server_version_num` qua Npgsql). Nhỏ hơn ⇒ lỗi nêu hai số, **không chạy**.
   - `ProcessStartInfo`: `UseShellExecute = false`, `CreateNoWindow = true`, **`ArgumentList`** (không ghép chuỗi):
     `--format=custom`, `--file=<đích>.partial`, `--host`, `--port`, `--username`, `--dbname`, `--no-password`.
     Mật khẩu (nếu có) **chỉ** đặt `Environment["PGPASSWORD"]` của tiến trình con; không có mật khẩu (chạy `--db=`) ⇒ không đặt, `pg_dump` tự dùng pgpass.
     `PGCONNECT_TIMEOUT=10`. Đọc stderr bất đồng bộ, giữ tối đa 8 KB làm lý do lỗi; **không** ghi log tham số / biến môi trường.
   - Xong: mã 0 **và** tệp `.partial` > 0 byte ⇒ đổi tên thành đích (`File.Move`, không ghi đè). Lỗi / huỷ / hết giờ (30 phút) ⇒ `Kill(entireProcessTree: true)`, xoá `.partial`.
   - Tách việc chạy tiến trình sau một interface nội bộ (`IProcessRunner`) để test không chạy `pg_dump` thật.

### Server — `src/Server/CmsAlarmNext.Server/Settings/BackupService.cs` (mới)
8. Dựng **chỉ khi chạy với CSDL** (`databaseOptions` có); bản mẫu / tệp cấu hình hỏng ⇒ không có (`UiServices.Backup = null`).
9. Thư mục thật = `Folder` hoặc mặc định `%ProgramData%\CMSAlarmNext\backup` (lấy bằng `Environment.GetFolderPath(CommonApplicationData)`).
   Thư mục mặc định **chưa có** ⇒ tạo với quyền chỉ `BUILTIN\Administrators`, `NT AUTHORITY\SYSTEM`, tài khoản đang chạy (FullControl, **không kế thừa**) —
   `FileSystemAclExtensions` có sẵn trong .NET 10, không thêm gói. Thư mục người dùng chọn: không đổi quyền; chưa có ⇒ tạo bình thường; không tạo / ghi được ⇒ lỗi rõ.
10. `RunNowAsync(AdminUser actor)`: kiểm `system.manage` (fail-closed) → `SemaphoreSlim(1,1)` **không chờ**: đang chạy ⇒ `Busy` → chạy → dọn tệp cũ (`SelectExpired`, xoá lỗi chỉ log)
    → lưu kết quả (bộ nhớ + `IBackupResultStore`, lỗi chỉ log) → nhật ký thao tác `backup_manual` (giao diện + `audit_log`, người thao tác = actor) → log giao diện.
11. Lịch: hẹn giờ nền **mỗi phút** (`TimeProvider`, không dùng luồng giao diện) gọi `BackupSchedule.IsDue`; đến hạn ⇒ chạy như trên với `Kind = Automatic`,
    nhật ký `backup_auto` (người thao tác `null`); đếm số lần thử trong ngày trong bộ nhớ. Khởi động: nạp kết quả gần nhất ⇒ chạy bù nếu đến hạn.
12. Trạng thái cho giao diện: `Running`, `LastResult`, `NextRun`, `Version` (tăng mỗi lần đổi); `ListFilesAsync()` — tối đa 50 tệp `.backup` của CSDL này, mới nhất trước
    (chạy ngoài luồng giao diện).
13. `DisposeAsync`: dừng hẹn giờ, huỷ lần đang chạy (diệt `pg_dump`), chờ ≤ 5 s.
14. `Demo/DemoEnvironment.cs`: tham số `Func<SystemSettingsCatalog, DemoAuditFeed, DemoLogFeed, BackupService>? backupFactory = null`, đưa vào `UiServices`, dừng trong `Dispose()`.
    `Program.cs`: có `databaseOptions` ⇒ truyền factory dựng `PgDumpBackupRunner`, `EfBackupResultStore`, `EfAuditLog`; gọi `Start()` cùng các `Start()` khác.

### Giao diện — `src/Server/CmsAlarmNext.Server.Ui/`
15. `Data/Backup.cs` (mới): `IDatabaseBackup` (mục 12 + `RunNowAsync` trả `BackupRunResult` có lý do: `Succeeded`, `Busy`, `PermissionDenied`, `Failed(lý do)`; `ResolvedFolder`).
    `Data/UiServices.cs`: thêm `IDatabaseBackup? Backup = null` (tham số cuối). `Data/SystemSettings.cs`: `SaveBackupSettingsAsync(...)`.
16. `Security/UiOperation.cs`: `DatabaseBackup` ("Op_DatabaseBackup", `Permissions.SystemManage`), thêm vào `All`.
17. `Pages/SystemDatabasePanel.cs` (mới), thay chữ "sẽ làm" ở tab 3 của `SystemPage`:
    - **Kết nối** (chỉ đọc, từ `Status.GetSnapshot().Database` + `DatabaseSetup.ActiveSource`): nguồn cấu hình, máy chủ:cổng, CSDL, tình trạng (chấm màu);
      nút **Cấu hình CSDL…** mở `DatabaseConfigDialog` đúng như thẻ CSDL ở Tổng quan (cùng `UiOperation.DatabaseConfig`). Không hiện mật khẩu, chuỗi kết nối.
    - **Sao lưu tự động**: ô bật / tắt, giờ (`DateTimePicker` chỉ giờ:phút), thư mục (ô + nút chọn thư mục; trống ⇒ chữ mờ là đường dẫn mặc định), giữ N ngày (`NumericUpDown` 1–365),
      `pg_dump` (ô + nút chọn tệp; trống = tự tìm); **Lưu** / **Hoàn tác** như tab Đơn vị sử dụng. Tắt ⇒ dải cảnh báo vàng "Chưa bật sao lưu tự động".
    - **Sao lưu**: lần gần nhất (thời gian, thủ công / tự động, thành công + tệp + dung lượng hoặc lý do lỗi màu đỏ), lần tự động kế tiếp, "Đang sao lưu…" khi chạy;
      nút **Sao lưu ngay** (`Gate.Require(…, UiOperation.DatabaseBackup)`; tắt khi đang chạy), **Mở thư mục** (`explorer.exe` qua `ArgumentList`, thư mục phải tồn tại);
      lưới tệp (Tên, Thời gian, Dung lượng) kiểu `UiGrid`.
    - `Backup == null` ⇒ thay hai phần sao lưu bằng dòng "Sao lưu chỉ có khi Server chạy với CSDL".
17b. **Từ review HT-01 (S1.1, chủ dự án duyệt 2026-12-05):** xem được trang mà cấu hình hệ thống **chưa nạp được** (`!Settings.IsLoaded` — CSDL chưa sẵn sàng /
    mất kết nối) ⇒ tab Đơn vị sử dụng và tab Cơ sở dữ liệu hiện dòng `SystemProblem_SourceUnavailable` (đã có khoá) thay vì form xám không lời giải thích;
    nạp xong ⇒ dòng tự mất. Sửa `Pages/SystemOrganizationPanel.cs` (`UpdateStatus` / `Synchronize`) + test trong `SystemPageTests.cs`.
    Khoá xem giữ như HT-01 sau S1.4: chưa đăng nhập ⇒ trang trống (không chữ / nút đăng nhập); thiếu quyền ⇒ chỉ dòng `System_Denied`.
18. Resx VI + EN cho mọi chữ mới (`Op_DatabaseBackup`, `SystemDb_*`, `Backup_*`, `SystemProblem_*` mới); xoá khoá `System_DatabasePlanned` khi hết dùng.

### Kiểm thử
19. `tests/CmsAlarmNext.Core.Tests/BackupScheduleTests.cs`: `IsDue` (trước giờ, đúng giờ, đã có bản sau giờ hẹn, bản thủ công trước giờ hẹn không tính, quá 3 lần, chưa đủ 30 phút,
    tắt, qua nửa đêm); `NextRun`; `FileName` (ký tự lạ, trùng tên); `SelectExpired` (giữ bản mới nhất kể cả khi mọi bản quá hạn, bỏ tệp khác mẫu / CSDL khác,
    `.partial` cũ); `BackupSettingsRules` (biên). `SystemSettingsServiceTests.cs`: thêm ca `SaveBackupSettingsAsync` (quyền, xung đột, nhật ký không có đường dẫn `pg_dump`).
20. `tests/CmsAlarmNext.Infrastructure.Tests/PgDumpBackupRunnerTests.cs` với `IProcessRunner` giả (**không chạy `pg_dump` thật**, không cần PostgreSQL):
    `ArgumentList` không chứa mật khẩu; mật khẩu chỉ ở biến môi trường; không mật khẩu ⇒ không đặt `PGPASSWORD`; mã 0 ⇒ đổi tên; mã khác / tệp rỗng / huỷ / hết giờ ⇒ xoá `.partial`,
    lý do lấy từ stderr (cắt 8 KB); so phiên bản; tìm `pg_dump` (thư mục giả). `SystemSettingsStoreTests.cs`: thêm ca khoá `settings.backup` (tích hợp, tự bỏ qua).
21. `tests/CmsAlarmNext.Server.Ui.Tests/BackupServiceTests.cs` (`FakeTimeProvider`, runner giả, thư mục tạm riêng mỗi test, xoá sau test):
    Sao lưu ngay thành công / thất bại / `Busy`; thiếu quyền ⇒ không chạy; dọn tệp cũ chỉ đúng mẫu; lịch chạy đúng giờ, chạy bù khi khởi động, tối đa 3 lần;
    `DisposeAsync` huỷ lần đang chạy; nhật ký `backup_manual` / `backup_auto`; ACL thư mục mặc định (gọi hàm tạo thư mục với đường dẫn tạm, đọc lại ACL: không kế thừa, đủ 3 chủ thể).
    `SystemDatabasePanelTests.cs` (STA): khoá xem; `Backup == null` ⇒ dòng "chỉ có khi chạy với CSDL"; lưu cấu hình; Sao lưu ngay gọi `Gate`; hiển thị kết quả lỗi;
    ảnh `ht03-database-{vi,en}-{1024,1280}.png` không cắt chữ.

## Được sửa — CHỈ các tệp này
- Mới: `src/Server/CmsAlarmNext.Core/Settings/Model/BackupSettingsRules.cs`, `…/Model/BackupSchedule.cs`, `…/Ports/BackupPorts.cs`;
  `src/Server/CmsAlarmNext.Infrastructure/Settings/PgDumpBackupRunner.cs`, `…/Settings/EfBackupResultStore.cs` (được thêm `ProcessRunner.cs` cùng thư mục nếu tách);
  `src/Server/CmsAlarmNext.Server/Settings/BackupService.cs`; `src/Server/CmsAlarmNext.Server.Ui/Data/Backup.cs`, `…/Pages/SystemDatabasePanel.cs`;
  test: `BackupScheduleTests.cs`, `PgDumpBackupRunnerTests.cs`, `BackupServiceTests.cs`, `SystemDatabasePanelTests.cs`.
- Sửa (tệp HT-01): `Core/Settings/Model/SystemSettings.cs`, `Core/Settings/UseCases/SystemSettingsService.cs`, `Infrastructure/Settings/EfSystemSettingsStore.cs`,
  `Server/Settings/SystemSettingsCatalog.cs`, `Server/Settings/MemorySystemSettingsStore.cs`, `Server.Ui/Data/SystemSettings.cs`, `Server.Ui/Pages/SystemPage.cs`,
  `Server.Ui/Pages/SystemOrganizationPanel.cs` (mục 17b), `Server.Ui/Localization/SystemFormat.cs`, test `SystemSettingsServiceTests.cs`, `SystemSettingsStoreTests.cs`,
  `SystemPageTests.cs` (mục 17b).
- Sửa: `src/Server/CmsAlarmNext.Server/Demo/DemoEnvironment.cs`, `…/Demo/README.md`, `…/Program.cs`; `src/Server/CmsAlarmNext.Server.Ui/Data/UiServices.cs`,
  `…/Security/UiOperation.cs`, `…/Resources/Strings.resx`, `…/Resources/Strings.en-US.resx`.
- `docs/tasks/HT-03-csdl-sao-luu.md` — chỉ ghi Trạng thái và Kết quả.
- Cần sửa tệp khác ⇒ ghi lý do vào Kết quả; tệp ngoài `tests/` thì dừng và hỏi.

## Không được
- **Làm khôi phục CSDL** (`pg_restore`, xoá / tạo lại CSDL) dưới bất kỳ hình thức nào.
- Chạy `pg_dump` / `psql` thật, chạy test tích hợp PostgreSQL, chạy Server / app thật — cần chủ dự án cho phép (Claude chạy khi được phép, kế hoạch mục 8).
- Đưa mật khẩu CSDL vào tham số dòng lệnh, tệp, log, thông báo lỗi, nhật ký thao tác; đọc / in `dbconfig.json`, pgpass, chuỗi kết nối thật, `.run/`.
- Ghi vào `%ProgramData%\CMSAlarmNext\` thật trong test (dùng thư mục tạm); xoá tệp ngoài thư mục tạm của test.
- Sửa `AuthenticationService`, `AdminSession`, `InactivityMonitor`, `DatabaseConfigDialog`, `DatabaseSetupService`; thêm migration / gói NuGet.
- Sửa / hoàn tác `src/Server/CmsAlarmNext.Server/Properties/launchSettings.json`; sửa `tiendotrienkhai.md`; dừng tiến trình Server của chủ dự án; chụp cả màn hình.
- Commit, push, đổi nhánh.

## Bẫy liên quan
- **Gotcha 5** (`--artifacts-path`), **Gotcha 6** (CRLF; resx UTF-8 có BOM), `TreatWarningsAsErrors`, WFO1000 — như HT-01.
- Xoá tệp là thao tác không hoàn tác: `SelectExpired` thuần + test kỹ; `BackupService` chỉ xoá đúng danh sách hàm trả về, trong đúng thư mục, không đệ quy.
- `Process`: đọc stdout / stderr **bất đồng bộ** (đọc đồng bộ dễ treo khi bộ đệm đầy); `Kill(true)` có thể ném khi tiến trình vừa thoát — bắt và bỏ qua đúng loại lỗi.
- Giờ hẹn là **giờ máy Server** (`TimeProvider.GetLocalNow()`); lưu kết quả bằng UTC, hiện bằng giờ máy. Test dùng `FakeTimeProvider` với múi giờ cố định.
- "Không rõ" không phải "thất bại": `pg_dump` thoát mã 0 nhưng đổi tên lỗi ⇒ `Failed` có lý do, không báo thành công.
- Hai Server dev cùng máy có thể cùng thư mục mặc định: tên tệp có tên CSDL + thời điểm; dọn chỉ đúng CSDL.
- `UiServices` thêm tham số cuối có mặc định để không sửa nơi dựng khác.

## Tự kiểm
- `dotnet build CmsAlarmNext.sln --artifacts-path <tmp>` — 0 cảnh báo; `dotnet test CmsAlarmNext.sln --artifacts-path <tmp>` — đạt hết (tích hợp tự bỏ qua); ghi số test.
- Ảnh `ht03-database-{vi,en}-{1024,1280}.png` — xem lại không cắt chữ, không lộ mật khẩu / chuỗi kết nối.
- `grep` mã mới: không có `PGPASSWORD` trong log / thông điệp lỗi; không có `Arguments =` (chỉ `ArgumentList`).
- `git status` + `git diff --stat`: chỉ tệp trong "Được sửa"; `file` tệp mới: CRLF.
- Ghi vào Kết quả: phần **chưa kiểm** (chạy `pg_dump` thật, test tích hợp) để Claude chạy khi chủ dự án cho phép.

## Kết quả — người triển khai ghi
- Tệp đã sửa:
- Đã kiểm / kết quả:
- Chưa kiểm / lý do:

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
