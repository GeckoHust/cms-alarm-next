# DB-01 — Cấu hình kết nối CSDL như VMS.Server (dbconfig.json, mật khẩu mã hoá, hộp Cấu hình CSDL) — 2026-11-22

Trạng thái: Chờ kiểm tra (chủ dự án duyệt 2026-11-22 "Duyệt đề xuất"; Claude làm xong cùng ngày, commit `4e48d31` trên `main`)
Loại: Tính năng
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-csdl-nen.md`, phiếu `DN-01-dang-nhap-loi-va-giao-dien-server.md`.
Căn cứ VMS (chỉ đọc): `VMSServer/Data/DBConfig.cs`, `VMSServer/Tools/DbConfigFile.cs`, `VMSServer/frmDatabaseConfig.cs`, `docs/Ke-hoach-Bo-cai-Inno.md` (S1).

## Bối cảnh
CMS chỉ nhận `--db=` không mật khẩu, mật khẩu qua pgpass / `PGPASSWORD` — máy chủ dự án không có pgpass, chưa có cách nhập mật khẩu trên giao diện.
Chủ dự án yêu cầu làm như VMS.Server. Đề xuất đã duyệt: giống VMS ở định dạng tệp, luồng và hộp cấu hình; khác ở nơi lưu (`%ProgramData%`, tránh lỗi S1
của bộ cài VMS), mã hoá DPAPI phạm vi máy (thay khoá AES viết cứng), không có mật khẩu mặc định, pool 20 (PostgreSQL dùng chung với VMS).

## Yêu cầu / tiêu chí nghiệm thu
1. Tệp `dbconfig.json` (Host, Port, Database, Username, EncryptedPassword) ở `%ProgramData%\CMSAlarmNext\config\`; `--db-config=<tệp>` đổi nơi lưu
   (đường dẫn tương đối tính từ thư mục exe). Ghi tệp tạm rồi thay; mật khẩu mã hoá DPAPI phạm vi máy (không thêm gói), không bao giờ ghi / log dạng thô.
2. Chuỗi kết nối dựng bằng `NpgsqlConnectionStringBuilder` (mật khẩu có `;` `=` vẫn đúng); giữ luật cũ (CSDL bị cấm, timeout 5 s / 30 s, pool 20,
   tên ứng dụng). `--db=` vẫn cấm mật khẩu trên dòng lệnh.
3. Chọn chế độ khi khởi động: `--db=` > tệp cấu hình > bản mẫu. `--no-db` = bản mẫu, không đọc tệp. Tệp có nhưng hỏng / không giải mã được ⇒
   **không** rơi về tài khoản mẫu: đăng nhập báo không xác thực được, thẻ CSDL báo lỗi cấu hình.
4. Thẻ CSDL ở Tổng quan: chưa cấu hình / cấu hình lỗi hiện rõ; bấm thẻ ⇒ hộp "Cấu hình CSDL": Host / Cổng / CSDL / User / Mật khẩu (để trống = giữ mật khẩu
   đã lưu), Kiểm tra kết nối (máy chủ, sai mật khẩu, CSDL chưa có, số migration chưa chạy), Cập nhật lược đồ (khi còn migration, hỏi xác nhận),
   Lưu ⇒ hỏi khởi động lại giao diện. CSDL đang Tốt ⇒ cần quyền `system.manage`; không Tốt / chưa cấu hình ⇒ mở không cần đăng nhập (như VMS).
5. Profile Visual Studio "Server (CSDL cmsnext)" dùng `<repo>\.run\config\dbconfig.json`; "Server (dữ liệu mẫu)" chạy `--no-db`.
6. Test tích hợp đọc được mật khẩu từ cùng tệp (`CMSNEXT_TEST_DBCONFIG`), đổi CSDL sang `cmsnext_test_a`; chữ VI + EN; build + test xanh.

## Được sửa — CHỈ các tệp này
- Infrastructure: `Database/{DatabaseOptions, DatabaseHealthCheck}.cs`, mới `Database/{DatabaseConfigFile, MachinePasswordProtector}.cs`.
- Server: `Program.cs`, `Properties/launchSettings.json`, `Demo/{DemoEnvironment, DemoServerStatusSource, README}`, mới `Database/{DatabaseStartup, DatabaseSetupService}.cs`.
- Server.Ui: `Data/{UiServices, ServerStatus}.cs`, mới `Data/DatabaseSetup.cs`, `Pages/OverviewPage.cs`, mới `Pages/DatabaseConfigDialog.cs`,
  `Security/UiOperation.cs`, `Resources/Strings.resx`, `Resources/Strings.en-US.resx`.
- Test: `tests/CmsAlarmNext.Infrastructure.Tests/**`, `tests/CmsAlarmNext.Server.Ui.Tests/**`.
- Phiếu này; `docs/Ke-hoach-csdl-nen.md` (ghi quyết định thay "mật khẩu chỉ qua pgpass").

## Không được
- Thêm gói NuGet; ghi / in / log mật khẩu; đọc `dbconfig.json` hay mật khẩu của VMS; tạo CSDL (`CREATE DATABASE`) từ giao diện; đụng `monitoringdb`,
  `cmsalarm_next`; dừng / đổi cấu hình `postgresql_vms`; commit khi chưa được yêu cầu; push.

## Bẫy liên quan
- Bài học VMS S1: tệp cấu hình nằm trong thư mục build sẽ bị đóng vào bộ cài ⇒ để ở `%ProgramData%` / `.run\`, không cạnh exe.
- DPAPI phạm vi máy: tệp chép sang máy khác không giải mã được (chủ ý) ⇒ báo lỗi rõ, không rơi về mặc định.
- `ConnectionString` chứa mật khẩu khi đọc từ tệp — chỉ hiển thị `Endpoint`, không log chuỗi kết nối.
- Analyzer CA1416 (API chỉ Windows) là lỗi build — gọi DPAPI phải có kiểm `OperatingSystem.IsWindows()`.
- Test tích hợp xoá sạch schema `public` — chỉ CSDL `cmsnext_test_*`.

## Tự kiểm
- `dotnet build`, `dotnet test`; vẽ ẩn hộp Cấu hình CSDL VI / EN.
- Chủ dự án: F5 profile CSDL ⇒ bấm thẻ CSDL ⇒ nhập mật khẩu ⇒ Kiểm tra ⇒ Cập nhật lược đồ ⇒ Lưu ⇒ khởi động lại ⇒ đăng nhập `admin`.
- Sau khi có tệp `.run\config\dbconfig.json`: Claude chạy test tích hợp với `CMSNEXT_TEST_DBCONFIG`.

## Kết quả — người triển khai ghi
- Tệp đã sửa (commit `4e48d31` trên `main`, chung với DN-01):
  - Mới: Infrastructure `Database/{DatabaseConfigFile, MachinePasswordProtector}.cs`; Server `Database/{DatabaseStartup, DatabaseSetupService}.cs`,
    `Identity/UnavailableAuthService.cs`; Server.Ui `Data/DatabaseSetup.cs`, `Pages/DatabaseConfigDialog.cs`; test `Infrastructure.Tests/DatabaseConfigTests.cs`,
    `Server.Ui.Tests/DatabaseSetupTests.cs`.
  - Sửa: `DatabaseOptions.cs` (+`DatabaseConnectionSettings`, `FromSettings`, `WithoutPooling`), `DatabaseHealthCheck.cs` (+`SqlState`), `Program.cs`
    (`ArgValue` dùng chung, chọn chế độ CSDL), `Properties/launchSettings.json`, `Demo/{DemoEnvironment.cs, README.md}`, `Data/{UiServices, ServerStatus}.cs`,
    `Pages/OverviewPage.cs`, `Security/UiOperation.cs` (+`DatabaseConfig`), resx VI / EN (+34 khoá), test `DatabaseTests.cs`, `IdentityTests.cs` (`TestDatabase`).
  - `docs/Ke-hoach-csdl-nen.md` (ghi bổ sung quyết định mật khẩu).
- Điểm cụ thể:
  - DPAPI gọi thẳng `crypt32` (`CryptProtectData`, cờ `LOCAL_MACHINE`, entropy riêng của ứng dụng) — Infrastructure vẫn `net10.0`, không thêm gói;
    `ProtectedData` chỉ có trong khung WindowsDesktop nên không dùng được ở Infrastructure. Bản giải mã trong bộ nhớ DPAPI được xoá trước `LocalFree`.
  - Không sửa `DemoServerStatusSource.cs` (có trong danh sách được sửa nhưng không cần): thẻ CSDL nhận trạng thái qua `databaseStatus` như trước.
  - Kiểm tra trong hộp cấu hình dùng kết nối không pool (`WithoutPooling`) như `BuildAdminConnectionString` của VMS; cập nhật lược đồ không huỷ giữa chừng
    (đóng hộp bị chặn lúc đang chạy).
- Đã kiểm / kết quả:
  - `dotnet build CmsAlarmNext.sln`: 0 cảnh báo. `dotnet test`: Core 54/54, Infrastructure 67/67, Server.Ui 181/181.
  - Test mới: mật khẩu có `;` `=` `"` dấu tiếng Việt qua builder; DPAPI khứ hồi / chuỗi hỏng / bản mã bị sửa; tệp: khứ hồi, không có mật khẩu thô, cùng tên
    trường VMS, không BOM, tệp hỏng ⇒ Invalid (không mặc định); khởi động: `--no-db`, `--db` thắng tệp, mật khẩu trên dòng lệnh bị từ chối, chưa có tệp, tệp tốt,
    tệp hỏng ⇒ không đăng nhập được; đường tương đối; dịch vụ cấu hình: giữ mật khẩu khi để trống, ánh xạ kết quả kiểm; hộp cấu hình đủ chữ VI / EN.
  - Vẽ ẩn hộp Cấu hình CSDL (còn migration / tệp lỗi) VI và EN: đủ chữ, không tràn.
  - **Chủ dự án chạy thật** (2026-11-22, F5 profile "Server (CSDL cmsnext)"): nhập mật khẩu trong hộp, Kiểm tra, Cập nhật lược đồ, Lưu ⇒ khởi động lại ⇒ đăng nhập
    `admin`. Tệp `.run\config\dbconfig.json` tạo lúc 18:04. Claude đọc lại bằng chính tệp (chỉ đọc, không in mật khẩu): giải mã được, CSDL Tốt,
    migration `Initial` + `Identity`, nhật ký đăng nhập đủ (chi tiết ở phiếu DN-01).
  - Test tích hợp với `CMSNEXT_TEST_DBCONFIG` (đổi CSDL sang `cmsnext_test_a`): Infrastructure 67/67 — người chạy test không cần biết mật khẩu.
  - **Claude tự rà** (`reviews/2026-11-22-dang-nhap-csdl/claude-review-v1.md`), đã sửa theo duyệt 2026-11-22 (commit `90e8b60`):
    S1.1 (P1) mật khẩu đã lưu chỉ dùng khi máy chủ / cổng / tài khoản không đổi; S1.3 (P2) không cập nhật lược đồ vào CSDL của ứng dụng khác
    (`DatabaseSchemaGuard`, kết quả kiểm "CSDL của ứng dụng khác"). Sau sửa: Core 59/59, Infrastructure 68/68 (test tích hợp thật trên `cmsnext_test_a`,
    gồm CSDL lạ không bị ghi), Server.Ui 194/194.
- Chưa kiểm / lý do:
  - Tệp cấu hình chép sang máy khác ⇒ không giải mã được: chỉ có test chuỗi mã hỏng / bị sửa (không có máy thứ hai).
  - Thẻ CSDL "Cấu hình CSDL lỗi" và mở hộp khi CSDL đang Tốt (cần quyền `system.manage`): có unit test, chủ dự án chưa thử trên F5.
  - Quyền thư mục `%ProgramData%\CMSAlarmNext\config\` (chặn người dùng thường đọc / sửa): việc của bộ cài GĐ2.

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
