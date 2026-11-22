# DN-01 — Đăng nhập: lõi Identity, CSDL, giao diện Server — 2026-11-22

Trạng thái: Chờ kiểm tra (chủ dự án duyệt 2026-11-22 "Duyệt, làm DN-01" — gồm các đề xuất Q-DN1…Q-DN5 và thao tác CSDL ở mục 5 kế hoạch; Claude làm xong cùng ngày, commit `4e48d31` trên `main`)
Loại: Tính năng
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-dang-nhap.md` (thiết kế đầy đủ), `docs/Ke-hoach-csdl-nen.md`.

## Bối cảnh
Giao diện Server chỉ có bộ xác thực mẫu `Demo/DemoAdminAuthService` (một tài khoản viết cứng). Phiếu này thay bằng đăng nhập thật lưu trong PostgreSQL
khi chạy với `--db`; trang quản lý người dùng / vai trò là DN-02.

## Yêu cầu / tiêu chí nghiệm thu
1. Project `CmsAlarmNext.Core` (net10.0, không gói ngoài): danh mục quyền, vai trò Quản trị (toàn quyền) + vai trò tuỳ chỉnh, chính sách mật khẩu, khoá tạm,
   UseCase đăng nhập / đổi mật khẩu / tạo quản trị mặc định. `Model/` không phụ thuộc `UseCases/`, `Ports/`.
2. Bảng `users`, `roles`, `role_permissions`, `user_roles`, `audit_log` (migration có Up / Down); mật khẩu băm PBKDF2-SHA256 600 000 vòng.
3. Lần đầu (bảng `users` trống, chưa có khoá `default_admin_created_at`): tạo `admin` / `Admin@12345`, buộc đổi mật khẩu khi đăng nhập lần đầu (Q-DN1).
4. Mật khẩu ≥ 8 ký tự, có chữ và số, khác tên đăng nhập / mật khẩu hiện tại / mật khẩu mặc định (Q-DN2). Sai 5 lần liên tiếp → khoá 15 phút, áp cả quản trị (Q-DN3).
   Tên đăng nhập không phân biệt hoa / thường (Q-DN4).
5. Giao diện Server: thao tác ghi kiểm quyền theo `UiOperation` (fail-closed); thiếu quyền → báo, từ chối; khoá tạm → báo thời điểm mở; buộc đổi mật khẩu;
   tự đổi mật khẩu qua menu ở ô đăng nhập. Chữ VI + EN.
6. Không có `--db` → bản mẫu như cũ. Nhật ký đăng nhập ghi `audit_log` và hiện ở trang Nhật ký thao tác.
7. `dotnet build` (cảnh báo là lỗi) + `dotnet test` xanh; test tích hợp chạy trên `cmsnext_test_a`.

## Được sửa — CHỈ các tệp này
- Mới: `src/Server/CmsAlarmNext.Core/**`, `tests/CmsAlarmNext.Core.Tests/**`, `src/Server/CmsAlarmNext.Infrastructure/Identity/**`, `Audit/**`,
  `Migrations/*_Identity*.cs`, `src/Server/CmsAlarmNext.Server/Identity/**`, `src/Server/CmsAlarmNext.Server.Ui/Security/{UiOperation.cs, ChangePasswordDialog.cs}`.
- Sửa: `CmsAlarmNext.sln`; Infrastructure: `CmsAlarmNext.Infrastructure.csproj`, `Database/CmsDbContext.cs`, `Migrations/CmsDbContextModelSnapshot.cs`;
  Server: `CmsAlarmNext.Server.csproj`, `Program.cs`, `Demo/{DemoEnvironment.cs, DemoAdminAuthService.cs, README.md}`;
  Server.Ui: `CmsAlarmNext.Server.Ui.csproj`, `Data/Auth.cs`, `Security/{AdminSession.cs, LoginDialog.cs}`, `Shell/MainForm.cs`,
  `Pages/{DevicesPage.cs, LogPage.cs}` (chỉ chỗ gọi `Require`), `Resources/Strings.resx`, `Resources/Strings.en-US.resx`;
  test: `tests/CmsAlarmNext.Infrastructure.Tests/**`, `tests/CmsAlarmNext.Server.Ui.Tests/**`.
- `docs/Ke-hoach-dang-nhap.md` (trạng thái, kết quả), `docs/Lo-trinh-trien-khai.md` (mục "Đã làm"), phiếu này.
- Bổ sung 2026-11-22 (chủ dự án: "chuyển sang chế độ dùng DB"): `src/Server/CmsAlarmNext.Server/Properties/launchSettings.json` — profile mặc định
  "Server (CSDL cmsnext)"; sau đó phiếu DB-01 đổi sang tệp `dbconfig.json` (mật khẩu mã hoá) thay cho `--db` + pgpass.

## Không được
- Làm API / JWT (G1-A6), trang Người dùng (DN-02); thêm / nâng gói NuGet; đụng `monitoringdb`, `cmsalarm_next`; ghi mật khẩu vào log / nhật ký;
  commit khi chủ dự án chưa yêu cầu; push.

## Bẫy liên quan
- Vai trò Quản trị tạo lúc chạy, **không** `HasData` (id cố định vào cột identity không đẩy sequence → lần thêm sau trùng khoá).
- PBKDF2 ~0,2–0,5 s: không chạy trên luồng giao diện.
- `AdminGate.Require` hiện nhận chữ đã dịch — đổi sang `UiOperation` để trình biên dịch bắt chỗ gọi sót.
- Test tích hợp xoá sạch schema `public` — chỉ chạy với CSDL `cmsnext_test_*`.
- `.cs/.md/.resx/.csproj` CRLF, UTF-8 không BOM.

## Tự kiểm
- `dotnet build CmsAlarmNext.sln`, `dotnet test` (Core, Infrastructure — có `CMSNEXT_TEST_DB`, Server.Ui).
- `dotnet ef database update` vào `cmsnext`; chạy Server với `--db`: đăng nhập `admin` → buộc đổi mật khẩu; sai 5 lần → khoá; đổi mật khẩu qua menu; VI / EN.

## Kết quả — người triển khai ghi
- Tệp đã sửa (commit `4e48d31` trên `main`, chung với DB-01):
  - Mới: `src/Server/CmsAlarmNext.Core/` (`Directory/Model/{Permissions, PermissionSet, UserAccount, PasswordPolicy, AdministratorRules}.cs`,
    `Directory/Ports/{IIdentityStore, IPasswordHasher, IAuditLog}.cs`, `Directory/UseCases/AuthenticationService.cs`);
    `tests/CmsAlarmNext.Core.Tests/`; Infrastructure `Identity/{IdentityEntities, EfIdentityStore, Pbkdf2PasswordHasher}.cs`, `Audit/AuditLogEntity.cs`
    (+ `EfAuditLog`), `Migrations/20261122094728_Identity*.cs`; Server `Identity/ServerConsoleAuthService.cs` (+ `MirroringAuditLog`);
    Server.Ui `Security/{UiOperation, ChangePasswordDialog}.cs`; test `Infrastructure.Tests/IdentityTests.cs`, `Server.Ui.Tests/LoginModuleTests.cs`.
  - Sửa: `CmsAlarmNext.sln`; `CmsDbContext.cs` (+5 DbSet), snapshot migration, 3 csproj (tham chiếu Core); `Program.cs`, `Demo/{DemoEnvironment,
    DemoAdminAuthService}.cs`, `Demo/README.md`; `Data/Auth.cs`, `Security/{AdminSession, LoginDialog}.cs`, `Shell/MainForm.cs`,
    `Pages/{DevicesPage, LogPage}.cs` (chỉ chỗ gọi `Require`), `Strings.resx` + `Strings.en-US.resx` (+25 khoá, đổi `Header_LoggedIn`, `Header_LoginTip`);
    test `DatabaseTests.cs` (danh sách bảng, chung collection PostgreSQL), `DemoTests.cs`, `TestSupport.cs`.
- Thiết kế đúng kế hoạch; điểm cụ thể:
  - Đăng nhập trả `PasswordChangeRequired` chỉ khi mật khẩu đúng, chưa tạo phiên, chưa đặt lại bộ đếm (lần đổi mật khẩu ngay sau đó đặt lại).
  - Tài khoản bị vô hiệu hoá / không tồn tại → "sai tên hoặc mật khẩu" (không lộ), vẫn tốn thời gian băm như sai mật khẩu.
  - Lỗi CSDL / nhật ký / tạo quản trị mặc định → "không xác thực được"; tạo quản trị mặc định chạy lúc khởi động, lỗi thì thử lại ở lần đăng nhập sau.
  - Tạo quản trị mặc định: giao dịch + `pg_advisory_xact_lock`; chỉ mục duy nhất `login_normalized`, `name_normalized`, một vai trò hệ thống (`ux_roles_single_system`).
  - Bộ đếm sai: một lệnh `UPDATE … RETURNING`. Đăng xuất ghi nhật ký trên luồng nền, `Program` chờ tối đa 3 s trước khi thoát.
  - Ô đăng nhập khi đã đăng nhập: menu Đổi mật khẩu / Đăng xuất; Ctrl+L vẫn đăng nhập / đăng xuất ngay. Thiếu quyền → hộp báo "Tài khoản … không có quyền: …".
- Đã kiểm / kết quả:
  - `dotnet build CmsAlarmNext.sln`: 0 cảnh báo, 0 lỗi. `dotnet test`: Core 54/54, Infrastructure 30/30, Server.Ui 159/159.
  - `dotnet ef migrations has-pending-model-changes`: không lệch; script idempotent Initial → Identity tạo 5 bảng.
  - Vẽ ẩn hộp đăng nhập (khoá tạm), đổi mật khẩu bắt buộc (3 lỗi chính sách), tự đổi mật khẩu — VI và EN: đủ chữ, không tràn.
  - **Test tích hợp PostgreSQL chạy thật** trên `cmsnext_test_a` (2026-11-22, mật khẩu lấy từ `.run\config\dbconfig.json` qua `CMSNEXT_TEST_DBCONFIG` — DB-01):
    Infrastructure 67/67, gồm migration Up / Down / Up, tạo quản trị mặc định 6 luồng đồng thời ⇒ một tài khoản, tên khác hoa / thường bị chỉ mục chặn,
    10 lần sai đồng thời ⇒ đếm đủ, khoá đúng hai lần, đăng nhập vai trò tuỳ chỉnh + băm lại + nhật ký.
  - **Chủ dự án chạy thật trên `cmsnext`** (2026-11-22, F5 profile CSDL): Cập nhật lược đồ ⇒ đã chạy `Initial`, `Identity`; Claude đọc lại (chỉ đọc):
    `admin` đã đổi mật khẩu, hết cờ buộc đổi; `audit_log` đủ chuỗi `default_admin_created` (18:04:27) → `login_password_change_required` →
    `password_changed` → `login_succeeded` (18:05:04) → `logged_out` "Thoát giao diện" (18:06:43 — chờ ghi khi thoát hoạt động).
  - **Claude tự rà** (`reviews/2026-11-22-dang-nhap-csdl/claude-review-v1.md`), đã sửa theo duyệt 2026-11-22 (commit `90e8b60`): S1.2 (P2) đăng nhập
    với tên không có tài khoản chỉ ghi nhật ký dạng che (`ab…(8 ký tự)`) — mật khẩu gõ nhầm ô tên không hiện ở trang Nhật ký. S1.5 (P3) duyệt không sửa.
- Chưa kiểm / lý do:
  - Người dùng không phải quản trị bị chặn trên giao diện thật: chỉ có unit test (chưa có DN-02 để tạo người dùng).
  - Khoá tạm sau 5 lần sai trên giao diện thật: chỉ có test tích hợp / unit (chủ dự án chưa thử trên F5).
  - Thời gian PBKDF2 600 000 vòng trên máy cấu hình thấp: chưa đo.

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
