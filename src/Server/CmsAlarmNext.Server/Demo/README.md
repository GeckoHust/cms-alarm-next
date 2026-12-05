# Dữ liệu mẫu của giao diện Server (bản mẫu GD-01)

Thư mục này cài các interface của `CmsAlarmNext.Server.Ui` bằng dữ liệu giả trong bộ nhớ để xem giao diện trước khi có lõi
(kế hoạch `docs/Ke-hoach-giao-dien-server.md`, mục 3).

- Không mở socket, không đọc / ghi CSDL, không gửi SMS / Email / Zalo, không ghi `%ProgramData%`.
- Cửa sổ luôn hiện nhãn **"Dữ liệu mẫu"** khi chạy bằng dữ liệu này.
- Ngôn ngữ chọn được lưu ở `%LocalAppData%\CMSAlarmNext\server-ui.json` (sở thích theo người dùng Windows).

## Tài khoản mẫu

| Tên đăng nhập | Mật khẩu |
|---|---|
| `admin` | `demo-1234` |

Chỉ dùng khi chạy **không** có `--db`. Người dùng / vai trò nằm trong bộ nhớ (`DemoIdentity.cs` + `Identity/MemoryIdentityStore.cs`) nhưng đăng nhập
và trang Người dùng chạy **lõi thật** (DN-02): đổi được mật khẩu, tạo được người dùng / vai trò để thử quyền; mất khi thoát. Có sẵn vai trò mẫu
"Trực ban" (ARM / DISARM, sửa bản đồ). **Phải gỡ `DemoIdentity` trước khi phát hành.**

## Đăng nhập thật (DN-01, chạy với `--db`)

Cấu hình CSDL (DB-01, như VMS.Server): tệp `dbconfig.json` (mật khẩu mã hoá DPAPI theo máy). Visual Studio: profile mặc định
**"Server (CSDL cmsnext)"** dùng `<repo>\.run\config\dbconfig.json`; lần đầu bấm thẻ CSDL ở Tổng quan ⇒ hộp Cấu hình CSDL ⇒ nhập mật khẩu,
Kiểm tra kết nối, Cập nhật lược đồ, Lưu ⇒ khởi động lại. Profile "Server (dữ liệu mẫu)" chạy `--no-db`. Bản cài: `%ProgramData%\CMSAlarmNext\config\`.
Dev / test vẫn dùng được `--db="Host=localhost;Database=cmsnext;Username=postgres"` (mật khẩu qua pgpass). Có CSDL ⇒ đăng nhập qua `Identity/ServerConsoleAuthService` → UseCase Core: mật khẩu băm PBKDF2
trong bảng `users`, quyền theo vai trò, sai 5 lần khoá 15 phút, nhật ký `audit_log` (hiện cả ở trang Nhật ký thao tác). Kế hoạch: `docs/Ke-hoach-dang-nhap.md`.

- CSDL phải chạy migration `Identity` trước (nút "Cập nhật lược đồ" trong hộp Cấu hình CSDL); thiếu bảng ⇒ đăng nhập báo "không xác thực được" (fail-closed).
- Tệp cấu hình có nhưng hỏng / chép từ máy khác ⇒ không đăng nhập được (không rơi về tài khoản mẫu) cho tới khi sửa trong hộp Cấu hình CSDL.
- Bảng `users` trống ⇒ Server tự tạo `admin` / `Admin@12345`, **buộc đặt mật khẩu mới** ở lần đăng nhập đầu. Chỉ tạo một lần (khoá `default_admin_created_at`
  trong `system_info`).
- Trang Thiết bị và Camera đọc / ghi CSDL; các trang khác vẫn là dữ liệu mẫu (nhãn "Dữ liệu mẫu" vẫn hiện).
- Trang Người dùng (DN-02) đọc / ghi bảng `users`, `roles`, `user_roles`, `role_permissions`; mỗi thao tác ghi `audit_log` trong cùng giao dịch.

## Thiết bị mẫu (GD-02)

- `DemoDeviceCatalog`: 120 thiết bị ADAM-6060 ở 4 địa điểm (1 thiết bị đã xoá mềm, vài thiết bị tắt / mất kết nối), mỗi 1,5 giây đổi vài kênh DI
  và thỉnh thoảng một thiết bị mất / có lại kết nối. "Kiểm tra kết nối" chỉ giả kết quả theo IP — **không mở kết nối**.
- Thử lưới lớn: `dotnet run --project src\Server\CmsAlarmNext.Server -- --demo-devices=5000` (1…20 000).
- GD-02c: thiết bị mẫu có sẵn đủ 6 DI + 6 DO (số kênh **đếm từ 0**: DI0–DI5, DO0–DO5); thiết bị thêm mới **chưa có kênh** — thêm / xoá ở tab Kênh,
  số kênh giới hạn theo hồ sơ (ADAM-6060: 0–5).
- Luật trong `DemoDeviceCatalog` (mã trùng, địa chỉ trùng, nhập nguyên khối…) chỉ để xem giao diện — **không phải đặc tả**, không chép sang Core.

## Camera (CAM-05)

- `--no-db` / `--legacy-db`: `DemoCameras` — 2 máy chủ VMS Pro giả, camera mẫu không gắn site. Luật là luật thật của lõi (`CameraCatalogService`), nơi lưu trong bộ nhớ; VMS Pro trả danh sách
  cố định, kiểm tra camera trực tiếp luôn "chưa rõ" — **không mở socket, không chạy VMS Core**.
- Có CSDL: trang Camera đọc / ghi bảng `vms_servers`, `cameras` (cần "Cập nhật lược đồ"). Có camera trực tiếp đang bật thì Server chạy VMS Core:
  `--vmscore=<thư mục hoặc exe>` (mặc định `{app}\vmscore`; profile dev trỏ `<repo>\.run\vmscore`). Cấu hình, log của Core ở `vmscore-data` cạnh thư mục `config`; cổng RTSP lưu ở
  `mediaconfig.json` cạnh `dbconfig.json`. Vai trò Media ở Tổng quan theo danh mục camera thật. Nhập / xuất Excel: không có mật khẩu. Máy đang chạy VMS Pro, hoặc Server khác đang giữ VMS Core ⇒ không chạy Core, báo lý do ở tab VMS Core.

## Luật cảnh báo và danh bạ (LCB-03)

- `AlarmCatalogs` dựng hai danh mục (luật thật của lõi). Có CSDL: bảng `alarm_rules` (và ba bảng con), `contacts` — cần "Cập nhật lược đồ". `--no-db` / `--legacy-db`: trong bộ nhớ.
- Trang Luật cảnh báo (LCB-05): `--no-db` có luật mẫu (`DemoRules`, có vài luật "Cần xem lại" và nhiều đầu vào chưa có luật); `--legacy-db` và có CSDL thì không trộn luật mẫu. Chỉ lưu cấu hình: không xử lý tín hiệu,
  không gửi tin, không điều khiển gì.
- Trang Thông báo, tab Danh bạ (LCB-04): `--no-db` có vài người nhận mẫu (`DemoContacts`, số / email giả), `--legacy-db` trống. Chưa đăng nhập hoặc không có quyền `notifications.manage` thì số điện thoại,
  email, Zalo ID bị che và không tìm được.
- Xoá kênh DI xoá luôn luật của kênh, xoá kênh DO gỡ output khỏi luật (CSDL: khoá ngoại CASCADE); nhật ký ghi từng luật. Danh mục luật chưa nạp được thì **không cho xoá kênh**.

## Bản đồ (MAP-04)

- `MapCatalogs` dựng danh mục bản đồ thật của lõi. Có CSDL: bảng `maps`, `map_items`, `map_images`, `map_icons` — cần "Cập nhật lược đồ". `--no-db`: trong bộ nhớ, có bản đồ mẫu (`DemoMaps`: tổng thể, toà nhà hai tầng,
  kho chưa có ảnh; ảnh nền vẽ bằng mã). `--legacy-db`: trong bộ nhớ, trống — không trộn bản đồ giả với thiết bị thật.
- Báo động trên bản đồ chưa có nguồn thật (G1-A4): bảng báo động trống, không tự phát báo động giả.
- Đầu vào mẫu DI0, DI1 là NC mà mức mẫu là 0 nên hiện "Đang kích hoạt" — đúng luật NO / NC.

## Trang Thiết bị đọc bản sao CSDL CMS cũ (chỉ đọc)

1. Tạo bản sao (máy dev, không ghi vào CSDL gốc): `.\scripts\dev\New-CmsAlarmNextDb.ps1` → `monitoringdb` ⇒ `cmsalarm_next`.
2. Mật khẩu PostgreSQL đặt trong `%APPDATA%\postgresql\pgpass.conf` hoặc biến `PGPASSWORD` của phiên — không ghi vào chuỗi kết nối / repo.
3. Chạy: `dotnet run --project src\Server\CmsAlarmNext.Server -- --legacy-db="Host=localhost;Database=cmsalarm_next;Username=postgres"`.
   Nhãn đầu cửa sổ: "Dữ liệu mẫu · Thiết bị: cmsalarm_next (chỉ đọc)". Các trang khác vẫn dùng dữ liệu mẫu.
- Trỏ vào `monitoringdb` (CSDL gốc) bị từ chối. Thêm / sửa / xoá / nhập báo "nguồn chỉ đọc"; "Kiểm tra kết nối" không mở kết nối tới ADAM.

## Thẻ CSDL kiểm CSDL thật (G1-A1)

`dotnet run --project src\Server\CmsAlarmNext.Server -- --db="Host=localhost;Database=cmsnext;Username=postgres"` — kiểm mỗi 10 s
(Tốt / Cảnh báo: còn migration / Lỗi / Chưa rõ). Mật khẩu qua pgpass / `PGPASSWORD`. Kế hoạch: `docs/Ke-hoach-csdl-nen.md`.

- Cấu hình hệ thống ở chế độ mẫu dùng kho bộ nhớ, mất khi thoát; không truy cập CSDL.
