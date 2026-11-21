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

Chỉ dùng để thử hộp đăng nhập, tự đăng xuất, thoát có xác nhận. **Phải gỡ / thay `DemoAdminAuthService` trước khi phát hành**
(bản thật: UseCase đăng nhập — mật khẩu băm trong CSDL, kiểm quyền, khoá khi sai nhiều lần, ghi nhật ký ở lõi).

## Thiết bị mẫu (GD-02)

- `DemoDeviceCatalog`: 120 thiết bị ADAM-6060 ở 4 địa điểm (1 thiết bị đã xoá mềm, vài thiết bị tắt / mất kết nối), mỗi 1,5 giây đổi vài kênh DI
  và thỉnh thoảng một thiết bị mất / có lại kết nối. "Kiểm tra kết nối" chỉ giả kết quả theo IP — **không mở kết nối**.
- Thử lưới lớn: `dotnet run --project src\Server\CmsAlarmNext.Server -- --demo-devices=5000` (1…20 000).
- GD-02c: thiết bị mẫu có sẵn đủ 6 DI + 6 DO (số kênh **đếm từ 0**: DI0–DI5, DO0–DO5); thiết bị thêm mới **chưa có kênh** — thêm / xoá ở tab Kênh,
  số kênh giới hạn theo hồ sơ (ADAM-6060: 0–5).
- Luật trong `DemoDeviceCatalog` (mã trùng, địa chỉ trùng, nhập nguyên khối…) chỉ để xem giao diện — **không phải đặc tả**, không chép sang Core.

## Trang Thiết bị đọc bản sao CSDL CMS cũ (chỉ đọc)

1. Tạo bản sao (máy dev, không ghi vào CSDL gốc): `.\scripts\dev\New-CmsAlarmNextDb.ps1` → `monitoringdb` ⇒ `cmsalarm_next`.
2. Mật khẩu PostgreSQL đặt trong `%APPDATA%\postgresql\pgpass.conf` hoặc biến `PGPASSWORD` của phiên — không ghi vào chuỗi kết nối / repo.
3. Chạy: `dotnet run --project src\Server\CmsAlarmNext.Server -- --legacy-db="Host=localhost;Database=cmsalarm_next;Username=postgres"`.
   Nhãn đầu cửa sổ: "Dữ liệu mẫu · Thiết bị: cmsalarm_next (chỉ đọc)". Các trang khác vẫn dùng dữ liệu mẫu.
- Trỏ vào `monitoringdb` (CSDL gốc) bị từ chối. Thêm / sửa / xoá / nhập báo "nguồn chỉ đọc"; "Kiểm tra kết nối" không mở kết nối tới ADAM.

## Thẻ CSDL kiểm CSDL thật (G1-A1)

`dotnet run --project src\Server\CmsAlarmNext.Server -- --db="Host=localhost;Database=cmsnext;Username=postgres"` — kiểm mỗi 10 s
(Tốt / Cảnh báo: còn migration / Lỗi / Chưa rõ). Mật khẩu qua pgpass / `PGPASSWORD`. Kế hoạch: `docs/Ke-hoach-csdl-nen.md`.
