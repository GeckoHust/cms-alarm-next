# Kế hoạch — Module đăng nhập (lõi Identity + giao diện Server)

> Ngày: 2026-11-22 · Người lập: Claude · Trạng thái: **chủ dự án duyệt 2026-11-22** ("Duyệt, làm DN-01" — chấp nhận các đề xuất mục 7). Phiếu: `tasks/DN-01-dang-nhap-loi-va-giao-dien-server.md`
> Liên quan: lộ trình mục 6 (G1-A6, G1-B4), `Ke-hoach-giao-dien-server.md` mục 4.2 ("Đăng nhập như VMS"), review S1
> (`reviews/2026-11-21-ke-hoach-truoc-trien-khai/claude-review-v1.md`), `Cau-truc-Server-chi-tiet.md` mục 3 (`Core/Directory`: User, Role).

## 1. Mục tiêu và phạm vi

Thay bộ xác thực mẫu (`Demo/DemoAdminAuthService`, một tài khoản viết cứng) bằng đăng nhập thật lưu trong PostgreSQL. Giao diện Server
dùng đăng nhập thật khi chạy với `--db=…`; không có `--db` thì giữ bản mẫu như hiện nay.

**Chủ dự án chốt (2026-11-22):**

| # | Câu hỏi | Chốt |
|---|---|---|
| 1 | Phạm vi đợt này | **Lõi + giao diện Server.** API JWT + refresh để G1-A6 (cần host ASP.NET), dùng lại lõi này |
| 2 | Mô hình vai trò | Vai trò **Quản trị** có sẵn (toàn quyền) + **thêm được vai trò tuỳ chỉnh**, mỗi vai trò chọn một tập quyền |
| 3 | Quản trị đầu tiên | Tài khoản mặc định **`admin` / `Admin@12345`** |

**Chia hai phiếu:**

- **DN-01 (kế hoạch này triển khai):** project `Core` (mô hình người dùng / vai trò / quyền, luật mật khẩu, khoá tạm, UseCase đăng nhập,
  đổi mật khẩu, tạo quản trị mặc định), bảng CSDL, băm mật khẩu, nhật ký đăng nhập, giao diện Server: đăng nhập thật, kiểm quyền theo
  thao tác, đổi mật khẩu.
- **DN-02 (đã làm 2026-12-05, phiếu `docs/tasks/DN-02-trang-nguoi-dung.md`):** trang **Người dùng** (menu 7): thêm / sửa / khoá người dùng, đặt lại mật khẩu, mở khoá; thêm / sửa / xoá vai trò
  tuỳ chỉnh và chọn quyền. **Cho tới khi có DN-02, chưa tạo được vai trò tuỳ chỉnh hay người dùng thứ hai từ giao diện.** DN-01 đã có
  bảng và cách tính quyền cho vai trò tuỳ chỉnh.

**Ngoài phạm vi:** API / JWT (G1-A6), đăng nhập WPF (G1-B4), phạm vi theo khách hàng / địa điểm (sau G1-A2, khi có bảng Directory),
cấu hình chính sách mật khẩu trên giao diện (Hệ thống → Phiên đăng nhập), công cụ khôi phục quản trị khi mất hết tài khoản.

## 2. Đối chiếu bản cũ

| Bản cũ (`cms_alarm_x64`) | Bản mới |
|---|---|
| Mật khẩu lưu **dạng chữ thường** trong CSDL, so khớp chuỗi trực tiếp (`UserCollection.GetUser`) | Băm PBKDF2-SHA256, salt riêng từng người dùng |
| "Nhớ đăng nhập" ghi **mật khẩu thô** vào tệp cấu hình | Bỏ, không lưu mật khẩu ở máy |
| Tên đăng nhập phân biệt hoa / thường | Không phân biệt (chuẩn hoá chữ thường), xem mục 7 |
| `Level` 0 = quản trị, > 0 = người dùng | Vai trò Quản trị có sẵn + vai trò tuỳ chỉnh có tập quyền |
| Không giới hạn số lần sai | Khoá tạm sau N lần sai liên tiếp |
| Không ghi nhật ký đăng nhập sai | Ghi bảng `audit_log` cả đăng nhập đúng / sai / khoá / đăng xuất / đổi mật khẩu |

Chuyển người dùng từ CSDL cũ: không chuyển được mật khẩu đúng nghĩa (bản cũ không băm, nên băm lại khi chuyển) → thuộc Migrator GĐ2.

## 3. Thiết kế

### 3.1 Project và phụ thuộc

```
src/Server/CmsAlarmNext.Core/           (MỚI, net10.0, không gói ngoài)
  Directory/Model/      UserAccount, Role, Permissions (danh mục quyền), PermissionSet, PasswordPolicy, LockoutPolicy
  Directory/Ports/      IIdentityStore, IPasswordHasher, IAuditLog
  Directory/UseCases/   AuthenticationService (đăng nhập, đổi mật khẩu, tạo quản trị mặc định)
src/Server/CmsAlarmNext.Infrastructure/ (+ tham chiếu Core)
  Identity/             bảng EF, EfIdentityStore, Pbkdf2PasswordHasher
  Audit/                bảng audit_log, EfAuditLog
src/Server/CmsAlarmNext.Server/         (+ tham chiếu Core)
  Identity/ServerConsoleAuthService.cs  nối IAdminAuthService (giao diện) ↔ AuthenticationService (Core)
src/Server/CmsAlarmNext.Server.Ui/      (+ tham chiếu Core: chỉ dùng hằng số quyền)
```

- `Model/` không phụ thuộc `UseCases/`, `Ports/` (quy tắc CLAUDE.md). `Core` không tham chiếu EF / Npgsql / WinForms.
- `Server.Ui` tham chiếu `Core` để dùng chung danh mục quyền, tránh hai bản hằng số lệch nhau. `Core` thuần nên không kéo theo hạ tầng.
- ArchitectureTests chưa có (G0-B) nên các luật trên chỉ kiểm bằng review trong đợt này.

### 3.2 Quyền và vai trò

**Danh mục quyền** (`Core/Directory/Model/Permissions.cs`, khoá chuỗi cố định, lưu vào CSDL theo khoá):

| Khoá quyền | Nhóm | Thao tác giao diện Server dùng quyền này |
|---|---|---|
| `devices.manage` | Thiết bị | `Op_DeviceAdd`, `Op_DeviceEdit`, `Op_DeviceDelete`, `Op_DeviceRestore`, `Op_DeviceImport`, `Op_ChannelAdd`, `Op_ChannelEdit`, `Op_ChannelDelete` |
| `devices.export` | Thiết bị | `Op_DeviceExport` |
| `arming.control` | Giám sát | `Op_Arm`, `Op_Disarm` |
| `support.export` | Nhật ký | `Op_ExportSupport` |
| `server.exit` | Hệ thống | `Op_Exit` |
| `users.manage` | Người dùng | (DN-02) |
| `map.edit`, `rules.manage`, `cameras.manage`, `notifications.manage`, `system.manage`, `license.manage` | theo menu 4.2 | (trang chưa làm, khai báo sẵn để vai trò tuỳ chỉnh chọn được) |

`Op_Login` không cần quyền.

**Luật (fail-closed):**

1. Vai trò **Quản trị** (`is_system = true`): có **mọi** quyền, kể cả quyền thêm ở bản sau. Không xoá, không đổi tên, không sửa tập quyền.
2. Vai trò tuỳ chỉnh: tập quyền chọn từ danh mục. Khoá quyền trong CSDL không có trong danh mục (vd quyền bị bỏ ở bản mới) → **bỏ qua**,
   không cấp, ghi log cảnh báo.
3. Người dùng có nhiều vai trò → quyền là hợp các vai trò. Không có vai trò nào → không có quyền nào (vẫn đăng nhập được, chỉ xem).
4. Lỗi khi đọc quyền → từ chối đăng nhập (`Unavailable`), không cấp quyền mặc định.
5. Thao tác giao diện chưa khai báo trong bảng ánh xạ → **từ chối**. Có test quét mọi khoá `Op_*` trong resx để bắt khoá bị quên.
6. Luôn phải còn ít nhất một người dùng **đang hoạt động** có vai trò Quản trị. Luật nằm trong Core; DN-02 dùng khi khoá / xoá / bỏ vai trò.

### 3.3 Mật khẩu và khoá tạm

| Việc | Đề xuất |
|---|---|
| Băm | PBKDF2-HMAC-SHA256 (`Rfc2898DeriveBytes.Pbkdf2` có sẵn trong .NET, **không thêm gói**), 600 000 vòng, salt 16 byte, kết quả 32 byte. Lưu dạng `pbkdf2-sha256$600000$<salt>$<hash>` để đổi tham số về sau: đăng nhập đúng mà tham số cũ → băm lại và lưu |
| So sánh | `CryptographicOperations.FixedTimeEquals`. Không có người dùng → vẫn kiểm với một chuỗi băm giả để thời gian trả lời như nhau |
| Thời gian | Khoảng 0,2–0,5 s / lần. Chạy trên thread pool, không chạy trên luồng giao diện |
| Chính sách | ≥ 8 ký tự, tối đa 128; có cả chữ và số; khác tên đăng nhập; khác mật khẩu hiện tại; khác mật khẩu mặc định `Admin@12345` |
| Khoá tạm | Sai **5** lần liên tiếp → khoá **15 phút**. Đăng nhập đúng → đặt lại bộ đếm. Trong lúc khoá, mật khẩu đúng cũng bị từ chối. Áp cả tài khoản quản trị |
| Bộ đếm sai | Tăng bằng một lệnh `UPDATE … SET failed_login_count = failed_login_count + 1` (nguyên tử), hai lần sai đồng thời không làm mất lần đếm |

### 3.4 Luồng đăng nhập (`AuthenticationService.AuthenticateAsync`)

1. Chuẩn hoá tên (trim, chữ thường invariant). Trống → `InvalidCredentials`, không gọi CSDL.
2. Đọc người dùng. Lỗi CSDL / thiếu bảng (chưa migrate) → `Unavailable` + log rõ lý do.
3. Không có người dùng → kiểm chuỗi băm giả → ghi `login_failed` → `InvalidCredentials`.
4. Đang khoá → ghi `login_rejected_locked` → `LockedOut(đến lúc)`.
5. Bị vô hiệu hoá → `InvalidCredentials` (không lộ trạng thái) + ghi nhật ký.
6. Sai mật khẩu → tăng bộ đếm; đủ 5 → khoá, ghi `locked_out`, trả `LockedOut`; chưa đủ → `InvalidCredentials`.
7. Đúng → đặt lại bộ đếm, `last_login_at`, băm lại nếu cần, tính quyền.
   - `must_change_password` = true → `PasswordChangeRequired`, **chưa tạo phiên**.
   - Ngược lại → `Succeeded(người dùng, tên hiển thị, là quản trị, tập quyền)`, ghi `login_succeeded`.

`ChangePasswordAsync(tên, mật khẩu hiện tại, mật khẩu mới)`: kiểm lại mật khẩu hiện tại theo đúng luồng trên (tính vào bộ đếm sai), kiểm
chính sách, lưu băm mới, `must_change_password = false`, ghi `password_changed`.

Nhật ký không bao giờ chứa mật khẩu.

### 3.5 Quản trị mặc định

`EnsureDefaultAdministratorAsync` chạy nền khi Server khởi động ở chế độ `--db`. Nếu CSDL lỗi lúc khởi động thì chạy lại ở lần đăng nhập kế tiếp.
Mọi bước nằm trong một giao dịch:

1. Chưa có vai trò hệ thống → tạo vai trò **Quản trị** (`is_system = true`).
2. Bảng `users` trống **và** `system_info` chưa có khoá `default_admin_created_at` → tạo `admin` / `Admin@12345` (băm),
   **`must_change_password = true`**, gán vai trò Quản trị, ghi khoá vào `system_info`, ghi `default_admin_created`.
3. Hai tiến trình cùng tạo → chỉ mục duy nhất trên tên đăng nhập chặn bản thứ hai → coi như đã tạo, không lỗi.

Khoá `system_info` bảo đảm không tạo lại tài khoản mặc định, kể cả khi ai đó xoá hết người dùng bằng SQL. Trường hợp đó cần công cụ khôi phục (ngoài phạm vi).

Vai trò Quản trị được tạo **lúc chạy**, không dùng `HasData` trong migration. Lý do: chèn id cố định vào cột `identity` của PostgreSQL không đẩy
sequence lên, nên lần thêm vai trò kế tiếp sẽ trùng khoá.

### 3.6 CSDL (migration `Identity`, có Up / Down)

| Bảng | Cột chính |
|---|---|
| `users` | `id` bigint identity, `login`, `login_normalized` (**unique**), `display_name`, `password_hash`, `is_disabled`, `must_change_password`, `failed_login_count`, `lockout_end` timestamptz null, `last_login_at`, `password_changed_at`, `created_at`, `updated_at` |
| `roles` | `id`, `name`, `name_normalized` (**unique**), `description`, `is_system`, `created_at`, `updated_at` |
| `role_permissions` | `role_id`, `permission` — khoá chính (`role_id`, `permission`), xoá theo vai trò |
| `user_roles` | `user_id`, `role_id` — khoá chính (`user_id`, `role_id`), xoá theo người dùng / vai trò |
| `audit_log` | `id`, `occurred_at` timestamptz (index), `actor_login`, `source` (`server_console`, sau này `api`), `action`, `target`, `detail` |

`snake_case` chữ thường, thời gian `timestamptz` UTC, theo `Ke-hoach-csdl-nen.md`. `audit_log` dùng chung cho nhật ký thao tác về sau
(dọn dữ liệu / partition để phiếu dọn dữ liệu GĐ2).

### 3.7 Giao diện Server

- `Data/Auth.cs`:
  - `AuthOutcome` thêm `LockedOut`, `PasswordChangeRequired`. `AuthResult` thêm `LockedUntil`.
  - `AdminUser` thêm `IsAdministrator`, `Permissions` (mặc định rỗng, tức là không có quyền: fail-closed) và `HasPermission`.
  - `IAdminAuthService` thêm `ChangePasswordAsync` (kết quả: thành công / sai mật khẩu hiện tại / vi phạm chính sách kèm lý do / đang khoá / không xác thực được).
- **Khoá thao tác có kiểu:** thêm `Security/UiOperation.cs` (vd `UiOperation.DeviceAdd` mang khoá `Op_DeviceAdd` và quyền `devices.manage`).
  `AdminGate.Require(owner, UiOperation)` thay cho `Require(owner, string)`. Hiện các chỗ gọi truyền **chữ đã dịch**. Nếu chỉ đổi nghĩa tham số
  `string` thì chỗ gọi bị sót vẫn biên dịch được; đổi sang kiểu riêng thì trình biên dịch bắt hết các chỗ gọi (`DevicesPage`, `LogPage`, `MainForm`).
- `AdminGate.Require`: chưa đăng nhập → hộp đăng nhập. Đã đăng nhập nhưng thiếu quyền → báo "Tài khoản {0} không có quyền: {1}", từ chối.
- `LoginDialog`:
  - Khi bị khoá: báo "Tài khoản tạm khoá đến HH:mm".
  - `PasswordChangeRequired`: hộp chuyển sang bước "Đặt mật khẩu mới" (mới + nhập lại), gọi `ChangePasswordAsync` với mật khẩu vừa gõ,
    xong thì tự đăng nhập lại. Huỷ thì không có phiên.
  - Xoá ô mật khẩu sau mỗi lần thử.
- `Security/ChangePasswordDialog.cs` (mới): tự đổi mật khẩu. Bấm ô trạng thái đăng nhập khi **đã** đăng nhập → menu **Đổi mật khẩu** / **Đăng xuất**
  (hiện tại bấm là đăng xuất ngay).
- Chữ mới thêm cả `Strings.resx` (VI) và `Strings.en-US.resx` (EN).
- Bản mẫu (`DemoAdminAuthService`): tài khoản mẫu là quản trị (toàn quyền), đổi mật khẩu trả "bản mẫu không hỗ trợ".

### 3.8 Nối vào Server (`Program.cs`)

- Có `--db`: dựng `CmsDbContext` factory từ `DatabaseOptions` có sẵn → `EfIdentityStore`, `Pbkdf2PasswordHasher`, `EfAuditLog`, `TimeProvider.System`
  → `AuthenticationService` → `ServerConsoleAuthService`. Truyền vào `DemoEnvironment.Create(auth: …)` (tham số mới). Các trang khác vẫn là dữ liệu mẫu,
  nên nhãn "Dữ liệu mẫu" vẫn hiện.
- Nhật ký đăng nhập ghi `audit_log` **và** đẩy vào feed "Nhật ký thao tác" đang hiển thị (feed hiện là bộ nhớ), để trang Nhật ký vẫn thấy.
- Không có `--db`: như hiện nay.

## 4. Kiểm thử

**Unit — `tests/CmsAlarmNext.Core.Tests` (MỚI), store và hasher giả trong bộ nhớ, `TimeProvider` tự viết (không thêm gói):**

- Quyền: quản trị có mọi quyền kể cả quyền mới; hợp nhiều vai trò; không vai trò → không quyền; khoá quyền lạ → bỏ qua.
- Đăng nhập: không có người dùng / sai mật khẩu / bị vô hiệu hoá → `InvalidCredentials` + nhật ký; sai 5 lần → `LockedOut`; đang khoá + mật khẩu đúng
  → vẫn `LockedOut`; hết 15 phút → đăng nhập được; đúng → đặt lại bộ đếm; `must_change_password` → `PasswordChangeRequired`, không có phiên;
  store ném lỗi → `Unavailable`; tham số băm cũ → băm lại.
- Đổi mật khẩu: từng luật chính sách; sai mật khẩu hiện tại tính vào bộ đếm.
- Quản trị mặc định: chạy hai lần chỉ tạo một; có khoá `system_info` thì không tạo lại; bảng có người dùng thì không tạo.
- Luật "còn ít nhất một quản trị hoạt động".

**Infrastructure.Tests:**

- `Pbkdf2PasswordHasher`: băm / kiểm đúng sai; hai lần băm cùng mật khẩu khác nhau (salt); chuỗi hỏng → thất bại, không ném lỗi; tham số cũ → cần băm lại.
- Tích hợp (chỉ chạy khi đặt `CMSNEXT_TEST_DB`, CSDL `cmsnext_test_a`, **xoá sạch schema `public`** như test hiện có): migration tạo đủ bảng, chạy lần hai không lỗi;
  Down rồi Up lại được; tên đăng nhập trùng khác hoa / thường bị chặn; 10 lần sai đồng thời → bộ đếm / khoá đúng; hai luồng cùng tạo quản trị mặc định → một tài khoản.

**Server.Ui.Tests:** `AdminSession` với kết quả mới; ánh xạ thao tác → quyền phủ mọi khoá `Op_*` trong resx; kiểm quyền fail-closed; khoá VI / EN đủ cặp.

**Build:** `dotnet build` (cảnh báo là lỗi) + `dotnet test` xanh. Chưa có `build.ps1` (G0-B), nên kiểm khoá VI / EN bằng test `LocalizationTests` hiện có.

**Chạy tay (F5):** `--db="Host=localhost;Database=cmsnext;Username=postgres"`:

1. Đăng nhập `admin` / `Admin@12345` → buộc đặt mật khẩu mới → vào được.
2. Sai 5 lần → thông báo khoá.
3. Đổi mật khẩu qua menu.
4. Đổi VI / EN thấy đủ chữ.
5. Không `--db` → bản mẫu như cũ.

**Không kiểm được trong đợt này:** người dùng không phải quản trị bị chặn trên giao diện thật (chưa có DN-02 để tạo; chỉ có unit test);
nhiều máy cùng đăng nhập (chưa có API); hiệu năng PBKDF2 trên máy cấu hình thấp (chỉ đo trên máy dev).

## 5. Thao tác CSDL cần chủ dự án cho phép

| Thao tác | CSDL | Ghi chú |
|---|---|---|
| `dotnet ef database update` (migration `Identity`: CREATE TABLE) | `cmsnext` (dev) | Chỉ thêm bảng, không đụng `system_info` |
| Tạo vai trò Quản trị + tài khoản `admin` (INSERT) khi chạy tay với `--db` | `cmsnext` | Tự động, một lần |
| Test tích hợp xoá sạch schema rồi migrate | `cmsnext_test_a` | Đã được phép từ D5 |

Không đụng `monitoringdb`, `cmsalarm_next`.

## 6. Tệp dự kiến

**Mới:**

- `src/Server/CmsAlarmNext.Core/**`
- `tests/CmsAlarmNext.Core.Tests/**`
- `src/Server/CmsAlarmNext.Infrastructure/Identity/**`, `Audit/**`, `Migrations/<thời điểm>_Identity*.cs`
- `src/Server/CmsAlarmNext.Server/Identity/ServerConsoleAuthService.cs`
- `src/Server/CmsAlarmNext.Server.Ui/Security/{UiOperation.cs, ChangePasswordDialog.cs}`
- Phiếu `docs/tasks/DN-01-dang-nhap-loi-va-giao-dien-server.md`

**Sửa:**

- `CmsAlarmNext.sln`
- `src/Server/CmsAlarmNext.Infrastructure/{CmsAlarmNext.Infrastructure.csproj, Database/CmsDbContext.cs, Migrations/CmsDbContextModelSnapshot.cs}`
- `src/Server/CmsAlarmNext.Server/{CmsAlarmNext.Server.csproj, Program.cs, Demo/DemoEnvironment.cs, Demo/DemoAdminAuthService.cs, Demo/README.md}`
- `src/Server/CmsAlarmNext.Server.Ui/`: `CmsAlarmNext.Server.Ui.csproj`, `Data/Auth.cs`, `Security/{AdminSession.cs, LoginDialog.cs}`, `Shell/MainForm.cs`,
  `Pages/{DevicesPage.cs, LogPage.cs}` (chỉ đổi chỗ gọi `Require`), `Resources/Strings.resx`, `Resources/Strings.en-US.resx`
- `tests/CmsAlarmNext.Infrastructure.Tests/**`, `tests/CmsAlarmNext.Server.Ui.Tests/{AdminSessionTests.cs, LocalizationTests.cs, …}`
- `docs/Lo-trinh-trien-khai.md` (ghi DN-01 / DN-02 vào mục "Đã làm" khi xong)

**Gói NuGet:** không thêm.

## 7. Cần chủ dự án chốt khi duyệt

| # | Câu hỏi | Đề xuất |
|---|---|---|
| Q-DN1 | Tài khoản `admin` / `Admin@12345` có **buộc đổi mật khẩu** ở lần đăng nhập đầu không? | **Có.** Mật khẩu mặc định ai cũng biết; chưa đổi thì máy nào cài cũng mở được bằng cùng một mật khẩu |
| Q-DN2 | Chính sách mật khẩu (mục 3.3) | ≥ 8 ký tự, có chữ và số, khác tên đăng nhập / mật khẩu cũ / mật khẩu mặc định |
| Q-DN3 | Khoá tạm | Sai 5 lần → khoá 15 phút, áp cả quản trị |
| Q-DN4 | Tên đăng nhập không phân biệt hoa / thường (bản cũ có phân biệt) | Không phân biệt — tránh hai tài khoản `Admin` và `admin` |
| Q-DN5 | Trang Người dùng / vai trò (DN-02) làm ngay sau DN-01? | Có — chưa có DN-02 thì chưa tạo được vai trò tuỳ chỉnh từ giao diện |

## 8. Rủi ro

- Đổi chữ ký `AdminGate.Require` chạm các trang đang có (`DevicesPage` ~20 chỗ gọi). Kiểu `UiOperation` giúp trình biên dịch bắt chỗ sót; vẫn phải thử tay trang Thiết bị.
- PBKDF2 600 000 vòng trên máy chủ yếu (D7) có thể ~1 s / lần đăng nhập. Nếu đo thấy chậm, giảm vòng theo số đo và ghi lại; định dạng lưu đã có tham số nên đổi được.
- Quyền trên giao diện chỉ là lớp ngoài. Khi các trang ghi qua UseCase thật (G1-A2), UseCase phải kiểm lại quyền của người thao tác (review S1).
- Đổi vai trò / khoá người dùng khi người đó đang đăng nhập: phiên hiện tại giữ quyền cũ đến khi đăng xuất / tự đăng xuất (30 phút). Kiểm lại theo thời gian thực để DN-02 / G1-A6.
