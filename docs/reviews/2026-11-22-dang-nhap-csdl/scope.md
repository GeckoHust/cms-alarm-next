# DN-01 Đăng nhập (lõi Identity + giao diện Server) và DB-01 Cấu hình kết nối CSDL — review code

## Vòng 1

- **Mốc code:** `main`, commit `4e48d31` (so với `670e369`: `git diff 670e369 4e48d31`). SDK .NET 10.0.4xx.
- **Claude đã tự rà trước** (`claude-review-v1.md`, mã `S1.x`): S1.1 (P1), S1.2, S1.3 **đã sửa** theo duyệt của chủ dự án — phần sửa nằm sau `4e48d31`
  (`git diff 4e48d31`, chưa commit tại lúc ghi); S1.4, S1.5 duyệt không sửa (`ledger.md`). Codex review cả phần sửa; không báo lại S1.4 / S1.5 nếu thiếu
  bằng chứng mới.
- **Kế hoạch / phiếu:** `docs/Ke-hoach-dang-nhap.md` (đã duyệt, mục 7 chấp nhận đề xuất Q-DN1…Q-DN5), `docs/tasks/DN-01-dang-nhap-loi-va-giao-dien-server.md`,
  `docs/tasks/DB-01-cau-hinh-ket-noi-csdl.md` (đề xuất đã duyệt: như VMS.Server nhưng `%ProgramData%`, DPAPI phạm vi máy, không mật khẩu mặc định, pool 20).
- **Phạm vi và tệp chính:**
  - Core (mới, thuần): `src/Server/CmsAlarmNext.Core/Directory/Model/*` (quyền, `PermissionSet`, chính sách mật khẩu, khoá tạm, tài khoản mặc định),
    `Directory/Ports/*`, `Directory/UseCases/AuthenticationService.cs`.
  - Infrastructure: `Identity/{IdentityEntities, EfIdentityStore, Pbkdf2PasswordHasher}.cs`, `Audit/AuditLogEntity.cs` (+`EfAuditLog`),
    `Migrations/20261122094728_Identity*.cs`, `Database/{CmsDbContext, DatabaseOptions, DatabaseHealthCheck, DatabaseConfigFile, MachinePasswordProtector}.cs`.
  - Server: `Identity/{ServerConsoleAuthService, UnavailableAuthService}.cs` (+`MirroringAuditLog`), `Database/{DatabaseStartup, DatabaseSetupService}.cs`,
    `Program.cs`, `Demo/{DemoEnvironment, DemoAdminAuthService}.cs`, `Properties/launchSettings.json`.
  - Server.Ui: `Data/{Auth, DatabaseSetup, ServerStatus, UiServices}.cs`, `Security/{UiOperation, AdminSession, LoginDialog, ChangePasswordDialog}.cs`,
    `Pages/{DatabaseConfigDialog, OverviewPage, DevicesPage, LogPage}.cs` (DevicesPage / LogPage chỉ đổi chỗ gọi `Require`), `Shell/MainForm.cs`, resx VI / EN.
  - Test: `tests/CmsAlarmNext.Core.Tests/*`, `Infrastructure.Tests/{IdentityTests, DatabaseConfigTests, DatabaseTests}.cs`,
    `Server.Ui.Tests/{LoginModuleTests, DatabaseSetupTests, DemoTests, TestSupport}.cs`.
- **Tiêu chí nghiệm thu:** mục "Yêu cầu" của hai phiếu.
- **Điểm cần soi:**
  1. **Fail-closed quyền:** mọi thao tác ghi đi qua `AdminGate.Require(UiOperation)`; quyền lạ / không vai trò / lỗi đọc quyền ⇒ từ chối; tệp cấu hình CSDL hỏng
     ⇒ `UnavailableAuthService`, không rơi về tài khoản mẫu. Quyền chỉ là lớp ngoài (UseCase thật chưa có — G1-A2).
  2. **Hộp Cấu hình CSDL mở không cần đăng nhập** khi CSDL không ở trạng thái Tốt (chưa cấu hình / lỗi / còn migration / chưa rõ) — như VMS.Server
     (`OverviewPage.OpenDatabaseConfig`). Đánh giá kịch bản lạm dụng tại máy chủ và có cách nào chặt hơn mà vẫn tự gỡ được khi CSDL hỏng.
  3. **Khoá tạm / bộ đếm sai:** `EfIdentityStore.RegisterFailedLoginAsync` (một `UPDATE … RETURNING`), thứ tự kiểm khoá → vô hiệu → mật khẩu
     trong `AuthenticationService.VerifyCredentialsAsync`; bộ đếm không đặt lại ở nhánh `PasswordChangeRequired`.
  4. **Tạo quản trị mặc định:** giao dịch + `pg_advisory_xact_lock`, khoá `default_admin_created_at`, vai trò hệ thống tạo lúc chạy (không `HasData`),
     chỉ mục `ux_roles_single_system`; thử lại khi lần khởi động lỗi (`ServerConsoleAuthService.EnsureInitializedAsync`).
  5. **Mật khẩu:** PBKDF2 (định dạng, giới hạn số vòng / độ dài, so sánh thời gian cố định, băm lại); băm giả cho tài khoản không có (lần đầu tạo lười);
     đổi mật khẩu bắt buộc giữ mật khẩu vừa gõ trong bộ nhớ hộp thoại; mật khẩu / chuỗi kết nối có lọt vào log, nhật ký, `ToString`, thông báo lỗi không.
  6. **DPAPI qua P/Invoke** (`MachinePasswordProtector`): khai báo `DATA_BLOB`, ghim bộ nhớ, `LocalFree`, xoá bản giải mã, cờ `LOCAL_MACHINE`; phạm vi máy
     ⇒ mọi tiến trình trên máy giải mã được (chủ ý, giống ngưỡng bảo vệ của VMS nhưng không còn khoá viết cứng).
  7. **Luồng / tài nguyên:** `Task.Run` cho băm + CSDL, `async void` handler ở `LoginDialog`, `ChangePasswordDialog`, `DatabaseConfigDialog` (huỷ khi đóng, chặn đóng
     khi đang cập nhật lược đồ); ghi nhật ký đăng xuất nền + `WaitForPendingWrites` 3 s khi thoát; `Application.Restart()` sau khi lưu cấu hình (tham số
     `--db-config=` tương đối tính từ thư mục exe).
  8. **CSDL:** migration `Identity` Up / Down; tên bảng / cột `snake_case`, `timestamptz`; `TestDatabase` (`CMSNEXT_TEST_DBCONFIG`) chỉ nhận `cmsnext_test_*`.
  9. **Nhật ký:** `actor_login` ghi tên đăng nhập người dùng gõ khi sai (nếu gõ nhầm mật khẩu vào ô tên thì mật khẩu vào nhật ký) — đánh giá có cần xử lý ở phạm vi này.
- **Ngoài phạm vi / không báo lại:** API / JWT (G1-A6), trang Người dùng / vai trò (DN-02), quyền thư mục `%ProgramData%` (bộ cài GĐ2), các mục đã ghi ở
  `docs/reviews/2026-11-21-*`. Luật trong `Demo/` là dữ liệu mẫu.
- **Kiểm chứng đã có:** `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test`: Core 54/54, Infrastructure 67/67 (gồm 7 test tích hợp chạy thật trên
  `cmsnext_test_a` qua `CMSNEXT_TEST_DBCONFIG`), Server.Ui 181/181. Chủ dự án chạy thật trên `cmsnext`: hộp Cấu hình CSDL ⇒ Cập nhật lược đồ ⇒ Lưu ⇒ khởi động lại
  ⇒ `admin` / mật khẩu mặc định ⇒ buộc đổi ⇒ đăng nhập ⇒ thoát; `audit_log` đủ chuỗi (chi tiết ở phiếu DN-01). Vẽ ẩn các hộp thoại mới VI / EN.
- **Môi trường chạy an toàn cho Codex:** được chạy `dotnet build` / `dotnet test` **không** đặt `CMSNEXT_TEST_DB` / `CMSNEXT_TEST_DBCONFIG` (test tích hợp tự bỏ qua).
  **Không** kết nối PostgreSQL, không đọc / dùng `.run\config\dbconfig.json`, không chạy app, không đọc cấu hình / mật khẩu của VMS. Không sửa mã nguồn, kế hoạch;
  không commit.
