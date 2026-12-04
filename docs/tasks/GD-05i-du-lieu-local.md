# GD-05i — Dữ liệu thử server một site Local (CSDL cmsnext_local) — 2026-12-04

Trạng thái: Xong (Claude, 2026-12-04; commit `e0788bd`) — chủ dự án yêu cầu "dựng dữ liệu thật 1 site để test", chọn: CSDL mới riêng, Device Gateway tắt, dùng **dữ liệu mẫu**
nhưng dồn hết về site Local (bản sao CMS cũ `cmsalarm_next` trên máy chỉ có 1 thiết bị).
Loại: Công cụ dev
Người triển khai: Claude
Người kiểm tra: Codex

## Công cụ `src/Tools/CmsAlarmNext.LocalSeed`
- `--from-demo`: dữ liệu mẫu của ứng dụng (thiết bị, kênh, camera, máy chủ VMS, danh bạ, luật, bản đồ + ảnh) ⇒ đưa hết về Local, xoá site mẫu ⇒ ghi thẳng vào các
  kho EF (giữ id, luật / bản đồ vẫn trỏ đúng) ⇒ đọc lại để kiểm số.
- Không `--from-demo`: chép thiết bị + kênh từ bản sao CMS cũ (`--source`, mặc định `cmsalarm_next`, giao dịch READ ONLY, từ chối `monitoringdb`) qua đường nhập
  Excel của trang Thiết bị.
- Mặc định chỉ xem trước; `--apply` tạo CSDL đích (chỉ tên `cmsnext_local*`) + migration rồi ghi; `--replace` xoá CSDL đích cũ trước.
- **Địa chỉ đổi sang dải RFC 5737** (198.51.100.x / 203.0.113.x cho thiết bị, 192.0.2.x cho camera / VMS): địa chỉ mẫu gốc 192.168.0.x trùng mạng LAN của máy dev —
  Server chạy với CSDL sẽ thử kết nối RTSP / đăng nhập VMS tới máy thật.
- Mật khẩu PostgreSQL lấy từ `dbconfig.json` (DPAPI), không in ra.
- Sửa ngoài công cụ: `Server/CmsAlarmNext.Server.csproj` (`InternalsVisibleTo` cho công cụ), `Server/Media/CameraCatalog.cs` (`internal State` để chép camera),
  `CmsAlarmNext.sln`.

## Đã chạy (2026-12-04)
- `LocalSeed --db-config=.run\config\dbconfig.json --from-demo --apply` ⇒ tạo `cmsnext_local` (7 migration), chép và đọc lại: 120 thiết bị (1 xoá mềm), 1 440 kênh,
  15 camera, 2 máy chủ VMS, 6 người nhận, 24 luật, 5 bản đồ, 0 site ngoài Local.
- Tệp cấu hình chạy riêng: `.run\config\dbconfig.cmsnext_local.json` (bản chép `dbconfig.json`, chỉ đổi Database; thư mục `.run` không vào git).
- Chạy Server: `CmsAlarmNext.Server.exe --db-config=<repo>\.run\config\dbconfig.cmsnext_local.json --no-device-gateway` ⇒ trang Camera: 14 camera Local ★, địa chỉ
  192.0.2.x, ô chọn site ẩn (chỉ Local), trạng thái "Chưa rõ" (VMS Core không chạy, VMS giả không trả lời).

## Chạy lại
```powershell
dotnet run --project src\Tools\CmsAlarmNext.LocalSeed -- --db-config=.run\config\dbconfig.json --from-demo --apply --replace
dotnet run --project src\Server\CmsAlarmNext.Server -- --db-config=.run\config\dbconfig.cmsnext_local.json --no-device-gateway
```
Luôn kèm `--no-device-gateway` khi chạy với `cmsnext_local`. Lần đầu đăng nhập: tài khoản `admin` tự tạo, buộc đổi mật khẩu.

## Chưa kiểm / giới hạn
- ARM của Local chưa đặt (hiện "chưa rõ" tới khi bấm ARM / DISARM).
- Công cụ chưa có test tự động (công cụ dev, chạy tay); chế độ chép từ CMS cũ mới thử xem trước với bản sao 1 thiết bị.

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
