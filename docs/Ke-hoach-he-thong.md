# Kế hoạch — Module Hệ thống (trang "Hệ thống" của giao diện Server)

> Trạng thái: **Đã duyệt 2026-12-05** — chủ dự án duyệt Q1–Q7 theo đề xuất (mục 9) · Lập: Claude, 2026-12-05
> Triển khai: **Codex** — HT-01, HT-03; **Claude** — HT-02 (Q6). Người không triển khai thì review.
> Phiếu: `docs/tasks/HT-01-khung-trang-he-thong.md`, `HT-02-bao-mat-phien.md`, `HT-03-csdl-sao-luu.md`.

## 1. Bối cảnh và mục tiêu

- Trang **Hệ thống** vẫn là `PlannedPage` (`Shell/PageCatalog.cs`), chữ "sẽ làm" còn theo kế hoạch cũ (`Ke-hoach-giao-dien-server.md` §4.2):
  đơn vị sử dụng · khách hàng · địa điểm · khu vực · vùng · mạng, cổng · CSDL, sao lưu · dọn dữ liệu · phiên đăng nhập.
- Từ GD-05 (`Ke-hoach-quan-ly-site.md`), khách hàng / địa điểm / khu vực / vùng **đã thay bằng Site một cấp** ⇒ bỏ khỏi module này.
- D8 (2026-12-05): tạm dừng thiết bị thật, tập trung giao diện + tính năng khác. Module Hệ thống không cần thiết bị.
- Mục tiêu: quản trị cấu hình hệ thống ngay trên giao diện Server — **thông tin đơn vị**, **chính sách phiên / khoá đăng nhập**,
  **CSDL + sao lưu** (sao lưu ngay, tự động hằng ngày, giữ N ngày). Mọi thay đổi kiểm quyền `system.manage` ở lõi và ghi nhật ký thao tác.

## 2. Đối chiếu CMS cũ (`frmOption`, chỉ đọc)

| Tab bản cũ | Nội dung | Bản mới |
|---|---|---|
| Đơn vị sử dụng | Tên đơn vị, Địa chỉ; chỉ đổi được khi đã đăng ký bản quyền | **HT-01** (thêm Điện thoại, Email). Khoá theo bản quyền: chờ GD-04 |
| Cơ sở dữ liệu | Tự sao lưu hằng ngày (giờ, thư mục, số ngày giữ), Sao lưu ngay, Khôi phục (+ sao lưu bản hiện tại trước), `pg_dump -F c` | **HT-03**, trừ khôi phục (mục 3) |
| Dọn dẹp dữ liệu | Xoá thủ công đến ngày (chỉ cũ hơn 7 ngày, lưu vết), kèm ảnh / video, kèm `tblLog`; tự động: cũ hơn N ngày lúc 02:00, ổ trống < N GB xoá cũ nhất, luôn giữ tối thiểu N ngày | **HT-04** sau G1-A2 — chưa có bảng sự kiện để dọn |
| Server – Client, VMS Core relay | IP / cổng máy chủ, chuyển tiếp luồng camera | Không thuộc module: cổng chờ D4; camera ở trang Camera |
| Thiết lập chung, Màn hình | Khởi động cùng Windows, tự khởi động lại, tự tắt còi, nhấp nháy bản đồ, popup camera, đăng nhập tự động | Không thuộc: chế độ dịch vụ (`Ke-hoach-server-hai-che-do.md`), luật, máy trạm WPF |
| Email & SMS, Zalo, Bảng LED, Đầu đọc thẻ | Tài khoản / thiết bị gửi | Trang Thông báo / Thiết bị |

## 3. Phạm vi

**Trong** — trang Hệ thống có 4 tab: **Đơn vị sử dụng** · **Bảo mật** · **Cơ sở dữ liệu** · **Dọn dữ liệu** (tab cuối chỉ ghi "sẽ làm" tới HT-04).

**Ngoài** (ghi lý do để không làm lẫn):

| Việc | Lý do / khi nào |
|---|---|
| Khôi phục CSDL | Phá huỷ dữ liệu, phải dừng Server và mọi kết nối; quy tắc dự án không tự khôi phục CSDL. Làm phiếu riêng cùng bộ cài (nâng cấp có sao lưu trước). Tạm thời: `pg_restore` thủ công |
| Máy chủ: cổng, HTTPS, bật / tắt vai trò | D4 chưa chốt; chế độ dịch vụ chưa làm. Trạng thái vai trò đã có ở Tổng quan |
| Khoá "Đơn vị sử dụng" theo bản quyền | Trang Bản quyền (GD-04) chưa có |
| Chép bản sao lưu sang UNC | Sau HT-03 (`Cau-truc-Server-chi-tiet.md` §6 ghi là tuỳ chọn) |
| Chính sách mật khẩu tuỳ chỉnh | Giữ cố định như DN-01 |
| Dọn dữ liệu (HT-04) | Sau G1-A2 (bảng sự kiện / vụ báo động) |

## 4. Thiết kế chung

### 4.1 Phân lớp

Cấu hình hệ thống là **việc chung, không thuộc vai trò** (`Cau-truc-Server-chi-tiet.md` §6: `BackupWorker`, `RetentionWorker`) ⇒ thư mục mới `Settings`.
Không đặt namespace `…Core.System` (đụng namespace `System`).

| Lớp | Tệp (mới trừ khi ghi khác) | Nội dung |
|---|---|---|
| Core | `Core/Settings/Model/SystemSettings.cs` | `OrganizationProfile`, `SecurityPolicy` (HT-02), `BackupSettings` (HT-03), `Versioned<T>`, `SystemSettingsState`, `SystemSettingsChanges`, `SystemSettingsProblem` / `SystemSettingsIssue`, `SettingsAuditActions` |
| | `Core/Settings/Model/*Rules.cs` | Chuẩn hoá + kiểm hợp lệ từng nhóm (hàm thuần) |
| | `Core/Settings/Ports/ISystemSettingsStore.cs` | `ICatalogStore<SystemSettingsState, SystemSettingsChanges, SystemSettingsProblem>` |
| | `Core/Settings/UseCases/SystemSettingsService.cs` | Kế thừa `CatalogService` (khoá ghi, kiểm quyền `system.manage` fail-closed, chưa nạp không ghi, đọc lại sau xung đột / lỗi hạ tầng, `Version`) |
| Infrastructure | `Infrastructure/Settings/EfSystemSettingsStore.cs` | Đọc / ghi `system_info` + `audit_log` trong một giao dịch |
| Server | `Server/Settings/SystemSettingsCatalog.cs`, `MemorySystemSettingsStore.cs` | Nối `ISystemSettingsCatalog` (giao diện) ↔ UseCase, nạp ở nền; kho bộ nhớ cho bản mẫu |
| Server.Ui | `Data/SystemSettings.cs`, `Pages/SystemPage.cs`, `Pages/System*Panel.cs`, `Localization/SystemFormat.cs` | Giao diện |

### 4.2 Lưu ở đâu — `system_info`, không cần migration

Bảng `system_info` (khoá / giá trị, `value` ≤ 4000 ký tự) đã có. Mỗi nhóm **một khoá JSON có `revision`**:

| Khoá | Nhóm | Phiếu |
|---|---|---|
| `settings.organization` | Đơn vị sử dụng | HT-01 |
| `settings.security` | Bảo mật | HT-02 |
| `settings.backup` | Cấu hình sao lưu | HT-03 |
| `backup.last_result` | Kết quả lần sao lưu gần nhất (ghi bởi máy, không qua `SystemSettingsService`) | HT-03 |

- **Không có dòng** ⇒ giá trị mặc định, `revision = 0`.
- **JSON hỏng / giá trị ngoài khoảng** ⇒ dùng mặc định (`revision = 0`), gọi `warning` (ghi log). Mặc định của Bảo mật là giá trị an toàn.
- **Ghi** (một giao dịch): đọc dòng `SELECT … FOR UPDATE`, so `revision` đang lưu (dòng hỏng = 0) với revision mong đợi — khác ⇒ `Conflict`;
  chưa có dòng ⇒ `INSERT … ON CONFLICT (key) DO NOTHING`, 0 dòng ⇒ `Conflict`; cùng giao dịch ghi `audit_log` (`AddConsoleAudit`). SQL tham số hoá.
- DTO JSON: lớp `public`, không lồng, `[JsonPropertyName]` tường minh (quy tắc obfuscation).
- Bản mẫu (không `--db`): kho trong bộ nhớ, mất khi thoát. Chạy `--db` / tệp cấu hình: kho CSDL (cùng điều kiện với Identity: `databaseOptions` có).

### 4.3 Giao diện chung

- `Pages/SystemPage.cs` thay `PlannedPage`; tab kiểu `TabHeader` như `NotificationsPage`; **mỗi tab một panel một tệp** (giảm sửa chồng giữa các phiếu).
- **Xem trang cần đăng nhập + `system.manage`** (như trang Người dùng): chưa đăng nhập / thiếu quyền ⇒ dòng hướng dẫn + nút đăng nhập, **không hiện dữ liệu**.
  *Đổi 2026-12-05 (chủ dự án): chưa đăng nhập ⇒ trang trống, không chữ / nút đăng nhập trong trang (đăng nhập ở thanh tiêu đề); thiếu quyền ⇒ chỉ dòng "không có quyền".*
  Lý do: trang có thông tin kết nối CSDL, thư mục sao lưu, chính sách khoá.
- Tab cấu hình là form trên trang (`FormGrid`), nút **Lưu** / **Hoàn tác** ở cuối. Lưu bật khi có thay đổi; lỗi lõi hiện dưới form, mỗi lỗi một dòng.
  Trang được giữ khi chuyển trang (MainForm không huỷ trang) ⇒ thay đổi chưa lưu còn nguyên khi quay lại.
- Đồng bộ: hẹn giờ 1 s theo `Version`. Chưa sửa ⇒ tự nạp giá trị mới; đang sửa ⇒ giữ nguyên, lưu sẽ báo "đã đổi ở nơi khác" (Conflict) và nạp lại.
- Thao tác: `UiOperation.SystemSettings` (`system.manage`) cho Lưu; `UiOperation.DatabaseBackup` (HT-03) cho Sao lưu ngay; mở hộp Cấu hình CSDL dùng `DatabaseConfig` có sẵn.
- Ghi chạy ngoài luồng giao diện; báo lỗi hạ tầng **một lần** ở giao diện (bài học DN-02: lớp nối không tự báo).
- Chữ VI + EN (`Strings.resx`, `Strings.en-US.resx`). Xoá khoá `Planned_System` khi không còn dùng.

### 4.4 Nhật ký thao tác (mã ổn định — `SettingsAuditActions`)

| Mã | Khi | Chi tiết (không chứa điện thoại, email, mật khẩu, đường dẫn đầy đủ tới tệp cấu hình) |
|---|---|---|
| `settings_organization_updated` | Lưu Đơn vị sử dụng | Tên đơn vị |
| `settings_security_updated` | Lưu Bảo mật | Giá trị cũ → mới |
| `settings_backup_updated` | Lưu cấu hình sao lưu | Bật / tắt, giờ, số ngày giữ |
| `backup_manual` | Bấm Sao lưu ngay (kết quả) | Thành công + tên tệp + dung lượng / lý do lỗi |
| `backup_auto` | Sao lưu tự động (kết quả), người thao tác `null` | Như trên |

## 5. Từng tab

### 5.1 Đơn vị sử dụng — HT-01

| Trường | Luật |
|---|---|
| Tên đơn vị | Bắt buộc, 1–200 ký tự sau khi bỏ khoảng trắng đầu / cuối |
| Địa chỉ | ≤ 300 |
| Điện thoại | ≤ 30; chỉ chữ số, khoảng trắng, `+ - . ( )` |
| Email | ≤ 100; trống hoặc dạng `a@b.c` đơn giản (một `@`, có dấu chấm sau `@`, không khoảng trắng) |

Chưa có dữ liệu ⇒ tab hiện gợi ý "Chưa nhập tên đơn vị". Đợt này **chỉ lưu và hiện trên trang**; nơi dùng (tiêu đề báo cáo, chữ ký thông báo, gói hỗ trợ) làm ở phiếu sau.

### 5.2 Bảo mật — HT-02

| Mục | Khoảng | Mặc định |
|---|---|---|
| Tự đăng xuất khi không thao tác | 5–480 phút (**không có "tắt"** — máy trực ban dùng chung) | 30 |
| Khoá tài khoản sau N lần nhập sai liên tiếp | 3–10 | 5 |
| Thời gian khoá | 1–120 phút | 15 |

- Hiệu lực: tự đăng xuất áp **ngay** cho phiên đang mở (`AdminSession.IdleTimeout`, `InactivityMonitor` tính lại);
  khoá áp từ **lần nhập sai kế tiếp**, không đổi `lockout_end` đang có.
- Lõi: `AuthenticationService` nhận nguồn chính sách (`Func<LockoutPolicy>`) đọc mỗi lần đăng nhập sai thay giá trị cố định.
  Chưa nạp / đọc lỗi / giá trị hỏng ⇒ `LockoutPolicy.Default` (5 lần / 15 phút), tự đăng xuất 30 phút.
- Lý do đề xuất Claude làm: chạm đăng nhập, khoá tài khoản, phiên — quy tắc chung "logic, tương tranh, bảo mật, phân quyền: tự làm".

### 5.3 Cơ sở dữ liệu — HT-03

**Phần Kết nối** (chỉ đọc): nguồn cấu hình (tệp / `--db` / chưa cấu hình / tệp hỏng), máy chủ:cổng, tên CSDL, tình trạng (từ `IServerStatusSource`),
nút **Cấu hình CSDL…** mở `DatabaseConfigDialog` có sẵn. Không hiện mật khẩu, chuỗi kết nối.

**Phần Sao lưu tự động** (cấu hình, lưu `settings.backup`):

| Mục | Khoảng | Mặc định |
|---|---|---|
| Sao lưu tự động hằng ngày | bật / tắt | **Tắt** (Q5) |
| Lúc | HH:mm giờ máy Server | 02:00 |
| Thư mục | đường dẫn tuyệt đối (ổ cục bộ hoặc UNC) | `%ProgramData%\CMSAlarmNext\backup` |
| Giữ bản sao lưu | 1–365 ngày | 14 |
| Đường dẫn `pg_dump.exe` | trống = tự tìm | trống |

**Phần Sao lưu**: lần gần nhất (thời gian, thủ công / tự động, kết quả, tệp, dung lượng / lý do lỗi), lần tự động kế tiếp, **Sao lưu ngay**, **Mở thư mục**,
lưới tệp sao lưu trong thư mục (50 tệp mới nhất: tên, thời gian, dung lượng). Chế độ mẫu / `--legacy-db` / tệp cấu hình hỏng ⇒ "Chỉ có khi Server chạy với CSDL".

**Chạy sao lưu** (`Infrastructure/Settings/PgDumpBackupRunner.cs`):
- Tìm `pg_dump.exe`: đường dẫn cấu hình (phải tồn tại, đúng tên tệp) → không thì `%ProgramFiles%\PostgreSQL\*\bin\pg_dump.exe` bản số lớn nhất. Không thấy ⇒ lỗi rõ.
- Kiểm phiên bản: số chính của `pg_dump --version` ≥ số chính máy chủ (`SHOW server_version_num`), không thì từ chối, báo hai số.
- Tiến trình: `ProcessStartInfo.ArgumentList` (không ghép chuỗi), `--format=custom --file=<tệp tạm> --host --port --username --dbname`,
  `UseShellExecute = false`, `CreateNoWindow = true`. **Mật khẩu chỉ qua biến môi trường `PGPASSWORD` của tiến trình con** — không qua tham số, không ghi tệp,
  không ghi log; chạy `--db=` (không mật khẩu) thì để `pg_dump` tự đọc pgpass. Đọc stderr (giới hạn 8 KB) làm lý do lỗi.
- Ghi `<tên>.partial` → exit code 0 và tệp > 0 byte mới đổi tên thành `.backup`. Lỗi / huỷ / hết giờ (30 phút) ⇒ diệt cây tiến trình, xoá `.partial`.
- Tên tệp: `cmsnext_<csdl>_<yyyyMMdd_HHmmss>.backup` (giờ máy); trùng ⇒ thêm `_2`, `_3`…
- **Giữ N ngày**: sau mỗi lần thành công, xoá tệp **khớp mẫu tên của đúng CSDL này** cũ hơn N ngày; **luôn giữ bản mới nhất**; không đệ quy thư mục con,
  không đụng tệp khác mẫu; xoá lỗi ⇒ log, không làm lần sao lưu thành thất bại. Xoá cả `.partial` của CSDL này cũ hơn 1 ngày (sót do mất điện).
- Thư mục mặc định do Server tạo: đặt quyền chỉ Administrators, SYSTEM và tài khoản đang chạy Server (bản sao lưu có băm mật khẩu) — Q7.
  Thư mục người dùng tự chọn: không đổi quyền.

**Lịch** (`Server/Settings/BackupService.cs`): chỉ dựng khi chạy với CSDL.
- Một lần một (`SemaphoreSlim`); đang chạy mà bấm Sao lưu ngay ⇒ báo "Đang sao lưu".
- Hẹn giờ nền mỗi phút (không chạy trên luồng giao diện). Đến hạn khi: bật **và** giờ máy ≥ giờ hẹn hôm nay **và** chưa có bản sao lưu thành công nào
  (thủ công hay tự động) sau giờ hẹn hôm nay **và** hôm nay thử chưa quá 3 lần, lần trước cách ≥ 30 phút. Server tắt lúc 02:00 ⇒ chạy bù khi khởi động.
  Logic "đến hạn chưa", "tệp nào cần xoá" là **hàm thuần trong Core** (`Core/Settings/Model/BackupSchedule.cs`) để test không cần đồng hồ / ổ đĩa thật.
- Kết quả: bộ nhớ + `backup.last_result` (ghi được thì ghi, lỗi chỉ log) + nhật ký thao tác (`backup_manual` / `backup_auto`) + log giao diện.
- Thoát Server: huỷ lần đang chạy, diệt `pg_dump`, chờ ≤ 5 s.

### 5.4 Dọn dữ liệu — HT-04 (sau G1-A2, chưa lập phiếu)

Định hướng (`Cau-truc-Server-chi-tiet.md` §6 + bản cũ): sự kiện / vụ báo động giữ N ngày (xoá partition tháng quá hạn); ảnh / video xoá cũ nhất khi ổ dưới ngưỡng;
log ứng dụng giữ N ngày; nhật ký thao tác giữ lâu (≥ 365 ngày); xoá thủ công chỉ dữ liệu cũ hơn 7 ngày, mọi lần xoá có lưu vết. Đợt này tab chỉ ghi "sẽ làm".

## 6. Chia phiếu, thứ tự, người làm

| Phiếu | Nội dung | Người triển khai | Review | Phụ thuộc |
|---|---|---|---|---|
| HT-01 | Lõi + kho cấu hình hệ thống, khung trang 4 tab + khoá xem, tab Đơn vị sử dụng | Codex | Claude | — |
| HT-02 | Tab Bảo mật: tự đăng xuất, khoá đăng nhập | Claude (Q6) | Codex | HT-01 |
| HT-03 | Tab Cơ sở dữ liệu: kết nối, sao lưu ngay / tự động / giữ N ngày | Codex | Claude | HT-01 |
| HT-04 | Tab Dọn dữ liệu | — | — | G1-A2 |

**Làm tuần tự HT-01 → HT-03 → HT-02**: ba phiếu cùng sửa `SystemPage.cs`, hai tệp resx, `SystemSettings.cs`, `SystemSettingsService.cs`,
`DemoEnvironment.cs`, `Program.cs` và Claude / Codex dùng chung một thư mục làm việc ⇒ không làm song song. Trong lúc Codex làm HT-03, Claude review HT-01 (chỉ đọc).
Mỗi phiếu: Codex xong ⇒ ghi Kết quả ⇒ Claude review theo `docs/reviews/README.md` ⇒ sửa (nếu cần, chủ dự án duyệt) ⇒ chủ dự án yêu cầu commit.

## 7. Kiểm thử

| Mức | Nội dung | Phiếu |
|---|---|---|
| Core (đơn vị) | Luật từng nhóm (biên dưới / trên, chuẩn hoá); service: thiếu quyền, chưa nạp, xung đột, không đổi gì, lỗi hạ tầng ⇒ đọc lại; nhật ký không chứa điện thoại / email | 01, 02, 03 |
| Core (đơn vị) | `BackupSchedule`: đến hạn / chưa (trước giờ, đã có bản sau giờ, quá 3 lần, chưa đủ 30 phút, qua nửa đêm); chọn tệp xoá (đúng mẫu, đúng CSDL, giữ bản mới nhất, bỏ tệp lạ) | 03 |
| Infrastructure (tích hợp, chỉ chạy khi có `CMSNEXT_TEST_DB`) | Đọc mặc định; lưu ⇒ đọc lại + `audit_log`; xung đột; JSON hỏng; tiếng Việt | 01, 02, 03 |
| Infrastructure (đơn vị) | Runner với **tiến trình giả** (không chạy `pg_dump` thật): tham số không chứa mật khẩu, mật khẩu chỉ ở biến môi trường, `.partial` → đổi tên, lỗi / hết giờ xoá `.partial`, so phiên bản | 03 |
| Server.Ui (STA) | Khoá xem; Lưu / Hoàn tác; lỗi từng dòng; đồng bộ theo `Version`; tab "sẽ làm"; ảnh VI / EN ở 1024 và 1280 px (`CMS_UI_PREVIEW_DIR`) | 01, 02, 03 |
| Server.Ui | Bảo mật: lưu ⇒ `AdminSession.IdleTimeout` đổi ngay; đăng nhập sai theo ngưỡng mới | 02 |

Build / test với `--artifacts-path <thư mục tạm riêng>` (bin bị phiên Server của chủ dự án khoá — Gotcha 5): `dotnet build CmsAlarmNext.sln` 0 cảnh báo,
`dotnet test CmsAlarmNext.sln` đạt hết.

## 8. Thao tác cần chủ dự án cho phép

| Thao tác | CSDL / tài nguyên | Ghi chú |
|---|---|---|
| Test tích hợp PostgreSQL | `cmsnext_test_a` (test xoá schema `public`) | Như DN-02 — chưa chạy khi chưa được phép |
| Chạy `pg_dump` thật một lần | CSDL thử của tài khoản, ghi tệp vào thư mục tạm | Chỉ đọc CSDL; HT-03 |
| Bật sao lưu tự động trên Server của chủ dự án | `%ProgramData%\CMSAlarmNext\backup` | Chủ dự án tự bật khi xem F5 |

Không chạy khôi phục CSDL. Không chạy Server / app với CSDL thật trong lúc làm phiếu (chỉ test harness).

## 9. Quyết định của chủ dự án

Chủ dự án duyệt **cả 7 mục theo đề xuất** (2026-12-05).

| # | Câu hỏi | Đã chốt (theo đề xuất) |
|---|---|---|
| Q1 | Phạm vi đợt này: 4 tab như mục 3; khôi phục CSDL, máy chủ / cổng, dọn dữ liệu để sau | Đồng ý |
| Q2 | Đơn vị sử dụng: Tên, Địa chỉ, Điện thoại, Email; chưa khoá theo bản quyền; đợt này chỉ lưu + hiện trên trang | Đồng ý |
| Q3 | Xem trang Hệ thống cần đăng nhập + `system.manage` | Đồng ý (như trang Người dùng) |
| Q4 | Bảo mật: khoảng giá trị mục 5.2; không cho tắt tự đăng xuất | Đồng ý |
| Q5 | Sao lưu tự động mặc định **Tắt** (quản trị bật), tab hiện cảnh báo vàng "Chưa bật sao lưu tự động"; bộ cài sau này bật sẵn | Tắt — máy dev có nhiều phiên Server / tài khoản, bật sẵn sẽ sinh tệp hằng ngày ngoài ý muốn |
| Q6 | HT-02 do Claude làm (chạm đăng nhập / phiên) hay giao Codex | Claude làm, Codex review |
| Q7 | Thư mục sao lưu mặc định do Server tạo chỉ cho Administrators, SYSTEM, tài khoản chạy Server đọc | Có |

## 10. Rủi ro

| Rủi ro | Xử lý |
|---|---|
| Mật khẩu CSDL lộ qua dòng lệnh / log | Chỉ qua `PGPASSWORD` của tiến trình con; test kiểm `ArgumentList` không chứa mật khẩu; không log biến môi trường |
| Xoá nhầm tệp khi dọn bản sao lưu cũ | Chỉ đúng mẫu tên + đúng CSDL, không đệ quy, luôn giữ bản mới nhất; hàm chọn tệp thuần, có test |
| Tệp sao lưu dở dang trông như tệp tốt | Ghi `.partial`, chỉ đổi tên khi `pg_dump` thoát mã 0 |
| `pg_dump` không có / cũ hơn máy chủ | Báo rõ, không coi là thành công; trạng thái tab hiện lỗi |
| Bản sao lưu chứa băm mật khẩu, mật khẩu thiết bị (mã hoá DPAPI máy) | Quyền thư mục mặc định (Q7); hướng dẫn chọn thư mục an toàn |
| Đổi chính sách khoá khi có tài khoản đang bị khoá | Không đổi `lockout_end` đang có; ngưỡng mới áp từ lần sai kế tiếp |
| Giá trị Bảo mật hỏng trong CSDL làm yếu bảo mật | Ngoài khoảng / hỏng ⇒ mặc định an toàn + log cảnh báo |
| Hai Server cùng CSDL cùng tự sao lưu | Chấp nhận (chỉ tốn ổ); tên tệp có thời điểm, không đè |
| Codex / Claude sửa chồng tệp | Tuần tự (mục 6); khối "Đang làm" trong `tiendotrienkhai.md` ghi tệp đang sửa |

## 11. Tài liệu sửa khi duyệt

- `Ke-hoach-giao-dien-server.md` §4.2 dòng 8 "Hệ thống" và §9 GD-03 / GD-04: trỏ sang kế hoạch này (khách hàng / địa điểm / khu vực / vùng đã thay bằng Site).
- `tiendotrienkhai.md` mục 3 / 6; trạng thái các phiếu HT-0x.
