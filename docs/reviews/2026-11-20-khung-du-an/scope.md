# Khung dự án CMS Alarm Next (giai đoạn 0)

## Vòng 1

- Mốc code/kế hoạch: repo mới `D:\My Projects\Github\cms-alarm-next`, **chưa có commit** (toàn bộ tệp chưa track). Người triển khai: Claude, 2026-11-20.
- Kế hoạch đã duyệt: `docs/Cau-truc-du-an-cms-alarm-next.md` mục 6 (bước tạo khung) + quyết định trong mục 7; chi tiết Server:
  `docs/Cau-truc-Server-chi-tiet.md`; ADR `docs/adr/0001`–`0006`.
- Phạm vi và tệp chính:
  - Tệp gốc: `global.json`, `Directory.Build.props`, `Directory.Packages.props`, `tests/Directory.Build.props`, `.gitattributes`,
    `.gitignore`, `.editorconfig`, `build.ps1`, `CmsAlarmNext.sln`, `CLAUDE.md`, `AGENTS.md`, `README.md`.
  - Server: `src/Server/CmsAlarmNext.Server/Program.cs`, `Roles/*.cs`, `appsettings.json`; `src/Server/CmsAlarmNext.Core/**`,
    `src/Server/CmsAlarmNext.Infrastructure/**`.
  - Device Gateway: `src/DeviceGateway/**` (hợp đồng driver, `DriverRegistry`, giữ chỗ driver ADAM, `LegacyDriverCatalog` + `lib/silversea/`).
  - Client: `src/Clients/**` (Client.Sdk, Desktop.Presentation, Desktop WPF + resx VI/EN). Công cụ: `src/Tools/**`.
  - Test: `tests/**` (unit, tích hợp Server, luật kiến trúc NetArchTest).
  - Web: `web/` (Fastify BFF + React/Vite, ESLint, test node:test). Mobile: `mobile/README.md` (chưa có Flutter SDK).
- Tiêu chí nghiệm thu (mục 6 tài liệu cấu trúc):
  1. `.\build.ps1` xanh: build .NET 0 cảnh báo (TreatWarningsAsErrors), test .NET, web lint + build + test.
  2. Server chạy với 6 vai trò rỗng, trả `/health/ready`; vai trò tuỳ chọn tắt được, vai trò lõi không tắt được.
  3. Desktop mở được cửa sổ trống, chữ lấy từ resx VI/EN.
  4. ArchitectureTests có các luật mục 3 tài liệu cấu trúc.
  5. `git status` sạch sau build (gitignore đúng); `.cs` CRLF; `web/` LF; `build.ps1` UTF-8 có BOM.
  6. Không có thực thể nghiệp vụ, schema CSDL, API thật, driver thật.
- Điểm cần soi:
  - Quy tắc phụ thuộc trong `tests/CmsAlarmNext.ArchitectureTests/DependencyRulesTests.cs` có đúng và đủ so với mục 3 tài liệu cấu trúc
    không; luật nào đang "đúng rỗng" vì chưa có kiểu.
  - `Program.cs`: thứ tự nguồn cấu hình (`%ProgramData%` rồi tham số dòng lệnh), đọc vai trò trước `Build()` (gotcha 1 trong CLAUDE.md),
    chạy Windows Service (`ContentRootPath`).
  - `ServerHealthClient`: phân biệt hết thời gian chờ với huỷ của người gọi.
  - `LegacyDriverCatalog`: chỉ đọc thông tin, không mở kết nối; xử lý `ReflectionTypeLoadException`.
  - Phiên bản gói NuGet/npm (`Directory.Packages.props`, `web/package.json`) và cài npm `--ignore-scripts`.
  - `.gitattributes` / `.editorconfig` khớp quy ước xuống dòng.
- Kiểm chứng đã có / môi trường chạy an toàn (máy dev, 2026-11-20):
  - `.\build.ps1`: .NET build 0 warning / 0 error; test: Core 1, Desktop.Presentation 2, DeviceGateway 5, Architecture 8,
    Server.Integration 5 — tất cả đạt; web: npm ci, lint, build, test 1/1 đạt; mobile bỏ qua (không có Flutter SDK).
  - Chạy `CmsAlarmNext.Server.exe` (cổng 5080, localhost): `/health/live` 200, `/health/ready` 200, `/api/v1/system/roles` trả 6 vai trò; đã tắt tiến trình.
  - `DeviceProbe --info`: nạp DLL `SilverSea.IODeviceX64` 1.2.4.8, liệt kê 14 driver, `Adam6060: 6 DI / 6 DO` — **không kết nối thiết bị**.
  - Mở `CmsAlarmNext.Desktop.exe`: cửa sổ tiêu đề "CMS Alarm Next", đóng bình thường (mã thoát 0).
  - `git add -A --dry-run`: 113 tệp (gồm thư mục review này), không có `bin/`, `obj/`, `node_modules/`, `dist/`; không có cảnh báo chuyển xuống dòng.
- Chưa kiểm:
  - Chạy dạng Windows Service thật (chưa đăng ký service — cần quyền quản trị, ngoài phạm vi khung).
  - Khung Flutter (chưa có SDK). Kết nối thiết bị thật. PostgreSQL (chưa có schema).
  - Log console khi chuyển hướng ra tệp hiện sai dấu tiếng Việt (mã trang console); log tệp (Serilog UTF-8) làm ở giai đoạn 1.
- Không làm khi review: không chạy lệnh có tác động thiết bị/CSDL; không sửa mã nguồn/kế hoạch; không commit.

### Cập nhật trước khi gửi Codex — đã tự review và sửa (2026-11-20)
- Claude tự review: `self-review-v1.md` (S1.1–S1.11), xử lý trong `ledger.md`. Chủ dự án duyệt phiếu `G0-R1`; đã sửa S1.1–S1.5, S1.10, S1.11.
- Tệp mới / đổi: `global.json`, `Directory.Build.props` (AnalysisLevel 10.0), `src/Server/CmsAlarmNext.Server/MachineConfiguration.cs`,
  `Program.cs`, `Properties/launchSettings.json`, `Roles/*Role.cs` (tách từ `Roles.cs`), `tests/CmsAlarmNext.Server.IntegrationTests/TestingServerFactory.cs`,
  `MachineConfigurationTests.cs`, `ServerSkeletonTests.cs`, `build.ps1` (`-ChecksOnly`, kiểm version + khoá VI/EN), `.gitignore` (`.run/`),
  `CLAUDE.md`, `docs/README.md`, `docs/quy-tac-chung.md`, `docs/Lo-trinh-trien-khai.md`, tài liệu lịch sử chuyển vào `docs/lich-su/`.
- Kiểm chứng lại: `.\build.ps1` xanh — build 0 warning; test .NET 27/27 (Server.Integration 11); web lint/build/test 1/1.
  Thử đảo điều kiện nạp cấu hình máy → test `Testing_environment_does_not_load_machine_configuration` fail (test có tác dụng); đã khôi phục.
  Thử làm lệch version web / xoá khoá EN resx / đổi khoá web EN → `build.ps1 -ChecksOnly` liệt kê đủ 4 lỗi, exit 1; đã khôi phục.
- Điểm cần soi thêm: `MachineConfiguration.ShouldLoad` (môi trường nào nạp cấu hình máy), bước kiểm trong `build.ps1`, lộ trình 2 luồng
  (`docs/Lo-trinh-trien-khai.md` mục 3–6) — phân chia sở hữu tệp có còn chỗ hai luồng phải sửa chung không.
- Chưa kiểm thêm: chạy `dotnet run` với profile `Dev` (logic môi trường đã có test), build bằng SDK 10.0.5xx (máy chưa có).
