# Ledger — Khung dự án CMS Alarm Next

| Mã | Mức | Tóm tắt | Kết luận | Xử lý | Bằng chứng/lý do | Chủ dự án duyệt |
|---|---|---|---|---|---|---|
| S1.1 | P2 | Build không tái lập giữa 2 máy (SDK feature band + AnalysisLevel latest + warnings as errors) | Đúng | Đã sửa (G0-R1) | `AnalysisLevel=10.0`, `rollForward=latestPatch` | Duyệt 2026-11-20 (G0-R1) |
| S1.2 | P2 | Test tích hợp nạp cấu hình máy thật `%ProgramData%` | Đúng | Đã sửa (G0-R1) | `MachineConfiguration` + `TestingServerFactory`; test đảo điều kiện → test fail (đã thử) | Duyệt 2026-11-20 (G0-R1) |
| S1.3 | P2 | Quy tắc chung chỉ ở hồ sơ người dùng, tài khoản 2 không có | Đúng | Đã sửa (G0-R1) | `docs/quy-tac-chung.md` + `@docs/quy-tac-chung.md` trong CLAUDE.md | Duyệt 2026-11-20 (G0-R1) |
| S1.4 | P2 | Tài liệu chồng chéo, thiếu nguồn "làm gì tiếp" | Đúng | Đã sửa (G0-R1) | `docs/README.md`, tài liệu lịch sử → `docs/lich-su/`, sửa liên kết | Duyệt 2026-11-20 (G0-R1) |
| S1.5 | P3 | `build.ps1` chưa kiểm version và khoá VI/EN như tài liệu hứa | Đúng | Đã sửa (G0-R1) | `build.ps1 -ChecksOnly`; thử lệch version / khoá resx / khoá web → báo lỗi, exit 1 (đã thử) | Duyệt 2026-11-20 (G0-R1) |
| S1.6 | P3 | Desktop chưa bắt lỗi toàn cục | Đúng | Để sau (G1-B4) | `App.xaml.cs` | Chờ |
| S1.7 | P3 | Server chỉ nghe localhost:5080, cổng chưa chốt | Đúng | Chờ quyết định (D4) | `appsettings.json` | Chờ |
| S1.8 | P3 | Tạo driver cũ mỗi lần tra số kênh, không giải phóng | Đúng | Không sửa — hiếm | Chỉ `DeviceProbe --info` gọi 1 lần | Chờ |
| S1.9 | P3 | Luật kiến trúc "đúng rỗng" | Đúng | Để sau (G1-A2) | Chưa có kiểu trong `Model/` | Chờ |
| S1.11 | P2 | 6 lớp vai trò chung một tệp — 2 luồng sửa cùng tệp | Đúng | Đã sửa (G0-R1) | 6 tệp `Roles/<Ten>Role.cs`, xoá `Roles.cs` | Duyệt 2026-11-20 (G0-R1) |
| S1.10 | P3 | Tên lớp vai trò trong tài liệu lệch code | Đúng | Đã sửa (G0-R1) | `Cau-truc-Server-chi-tiet.md` §3 | Duyệt 2026-11-20 (G0-R1) |
