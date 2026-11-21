# Kế hoạch — Server hai chế độ (giao diện WinForms + Windows Service) theo cách VMS.Server

> Ngày: 2026-11-21 · Luồng A (`lane/a`) · Người lập: Claude · Trạng thái: **chủ dự án đã duyệt 2026-11-21**
> Thay cho `lich-su/Ke-hoach-server-manager.md` (Server Manager — đã bỏ). Quyết định: `adr/0009-server-hai-che-do.md`.
> **2026-11-21: chủ dự án yêu cầu gỡ toàn bộ phần triển khai G1-S1…S4, chỉ giữ kế hoạch — chờ chủ dự án chỉnh lại kế hoạch.**
> Code, ADR 0008/0009, phiếu và các sửa tài liệu khác đã trả về như `main`; bản cũ còn trong lịch sử git (`7d9a17c` … `918ead5` trên `lane/a`).

## Bối cảnh

- Chủ dự án muốn "giao diện quản lý" của phần mềm Server. Đã làm theo hướng ứng dụng riêng **Server Manager** (WPF, G1-S2 —
  commit `7ca8e8a`, `be3d651` trên `lane/a`, chưa gộp `main`). Sau khi đối chiếu VMS.Server, chủ dự án chốt (2026-11-21):
  **Server học cách VMS.Server, bỏ Server Manager.**
- Cách VMS.Server (`D:\My Projects\VMSPro\VMSServer\Program.cs`, `Hosting\SingleInstanceGuard.cs`, `Hosting\VmsWindowsService.cs`,
  `Tools\WindowsServiceInstaller.cs`, `docs\Ke-hoach-Windows-Service.md`): một exe, không tham số = giao diện WinForms (F5),
  `--service` = Windows Service không cửa sổ, `--headless` để debug; loại trừ nhau bằng mutex `Global\…` do **một luồng riêng**
  giữ (Mutex .NET thuộc về luồng); mở giao diện khi service đang chạy → hỏi dừng service; thoát giao diện → trả quyền chạy cho
  service nếu service đăng ký cho đúng exe này; service không giành được mutex trong 60 s → dừng mã lỗi để Recovery chạy lại;
  lõi (`ServerHost`) không phụ thuộc giao diện, form chỉ nghe sự kiện.
- Quyết định chủ dự án (2026-11-21):
  1. Giao diện Server viết bằng **WinForms như VMS** (MainForm + form, biểu tượng khay khi chạy giao diện).
  2. Cấu hình nghiệp vụ có ở **cả hai**: form trong giao diện Server (gọi thẳng UseCase trong tiến trình) và WPF client
     (G1-B5, qua API) — dùng chung một bộ UseCase.
  3. Chương trình khay riêng kiểu VMS Server Monitor: **để sau**.
- Chưa có CSDL (D5 hoãn) → đợt này: gỡ Server Manager, khung hai chế độ, cửa sổ chính trạng thái. Form quản lý nghiệp vụ làm sau G1-A1/A2.
- `main` đã gộp `lane/b` (G1-01, G1-B1, G1-B2, G1-B4) và có thêm dòng `Microsoft.Extensions.Logging.Abstractions` trong
  `Directory.Packages.props` — trùng dòng Server Manager đã thêm ở `lane/a` → gỡ Server Manager **trước** khi chủ dự án gộp
  `main` vào `lane/a` (nếu không: hai `PackageVersion` trùng → NU1506 thành lỗi do `TreatWarningsAsErrors`).

## Thiết kế

### Chế độ chạy (một exe `CmsAlarmNext.Server.exe`)

| Chế độ | Cách vào | Cửa sổ | Mutex |
|---|---|---|---|
| Giao diện | không tham số (F5, kích đúp) | MainForm + khay | giành ngay trước khi cấu hình log; có chủ → service đang chạy: hỏi (G1-S6), không thì báo "đã có bản đang chạy" rồi thoát |
| Service | `--service` hoặc đang chạy dưới SCM (`WindowsServiceHelpers.IsWindowsService()`) | không | hosted service **đăng ký đầu tiên** chờ ≤ 60 s (SCM đã nhận báo danh; Kestrel và Device Gateway chỉ chạy sau đó); không được → dừng, mã thoát 1 |
| Headless | `--headless` | không, gắn console cha nếu có (`AttachConsole`) để `dotnet run` thấy log | giành ngay; không được → log + mã thoát 1 |
| Testing | môi trường `Testing` (WebApplicationFactory) | không | không dùng — test không bao giờ mở cửa sổ |
| Lệnh một lần (G1-S6) | `--service-control=start\|stop\|restart`, `--startup=none\|service` | — | — |

- Tên mutex: Production `Global\CMSAlarmNext.Server`; Development `Global\CMSAlarmNext.Server.Dev.<băm thư mục worktree>` — hai
  luồng (5080/5081) không chặn nhau, nhưng một worktree không chạy được hai bản (chặn hai bản cùng đọc một ADAM khi dev).
- Log tệp Server chuyển `shared: true` (lúc chuyển giao giao diện ↔ service có hai tiến trình cùng ghi); giữ BOM UTF-8 (G1-S1).
- Manifest: Release `requireAdministrator` (giao diện dừng/chạy service, ghi `%ProgramData%`, như VMS); Debug `asInvoker`
  (F5 / `dotnet run` không cần Visual Studio chạy quyền quản trị). Service không bị ảnh hưởng bởi manifest.
- `OutputType` = `WinExe` (như VMS; không hiện console khi kích đúp).

### Cấu trúc code

- `Program.cs`: bỏ top-level statements → `public partial class Program { [STAThread] public static int Main(string[] args) }`
  (WebApplicationFactory cần `Program` là class không static; nó gọi `Main` trên luồng nền với tham số `--environment=Testing`
  → nhận ra Testing trước khi dựng host — đã có test `Testing_environment_does_not_load_machine_configuration` chứng minh).
- Phần dựng host hiện có (cấu hình máy, log, OpenAPI, health, vai trò, endpoint) tách sang `Hosting/ServerApplication.cs`
  (`CreateBuilder`, `Build`) — dùng chung cho mọi chế độ, không đổi hành vi.
- `Hosting/ServerMode.cs` (luật thuần: tham số + môi trường + SCM → chế độ, tên mutex) — unit test.
- `Hosting/SingleInstanceGuard.cs` (chép ý VMS: luồng chuyên trách giành/giữ/nhả, `TryAcquireAsync`, `ReleaseAsync`),
  `Hosting/SingleInstanceHostedService.cs` (chế độ service).
- Trạng thái cho giao diện (không phụ thuộc WinForms): `Hosting/ServerRuntime.cs` đăng ký singleton — vai trò (`RoleStatus`),
  `SystemInfo`, trạng thái host (khởi động / chạy / đang dừng / lỗi + lý do), kiểm health trong tiến trình (`HealthCheckService`);
  `Hosting/RecentLogProvider.cs` — `ILoggerProvider` giữ N dòng log gần nhất + sự kiện cho tab Nhật ký.
- Giao diện WinForms trong `src/Server/CmsAlarmNext.Server/Ui/` (như VMS: `MainForm`, form chờ dừng, `UiText` đọc resx,
  `TrayIcon`); chữ trong `Resources/Strings.resx` + `Strings.en-US.resx` của project Server (build.ps1 kiểm cặp khoá).
  `<UseWindowsForms>true</UseWindowsForms>` trong project Web SDK; bỏ global using `System.Windows.Forms`/`System.Drawing`
  khỏi phần lõi (chỉ `using` trong `Ui/`) để tránh trùng `Timer`… — **kiểm bằng spike đầu G1-S4**; không được → tách project
  `CmsAlarmNext.Server.Ui` (WinForms) với giao tiếp qua `ServerRuntime`.
- ArchitectureTests (chỉ thêm luật): kiểu trong `CmsAlarmNext.Server` ngoài namespace `CmsAlarmNext.Server.Ui` không phụ thuộc
  `System.Windows.Forms` (lõi không gọi MessageBox — quy tắc Windows Service); `Core`, `Infrastructure` không phụ thuộc WinForms.

### Vòng đời ở chế độ giao diện

- `Main` (STA): giành mutex → dựng host → `Application.Run(MainForm)`; `MainForm.Shown` gọi `app.StartAsync()` trên thread pool
  (UI không treo); lỗi khởi động (vd trùng cổng) → hiện trên MainForm + log, không đóng cửa sổ.
- Nút X → ẩn xuống khay (Server vẫn chạy). Thoát thật: menu khay / Hệ thống → **hỏi xác nhận** ("dừng xử lý báo động") →
  form chờ + `app.StopAsync()` ngoài UI thread → nhả mutex → (G1-S6: chạy lại service nếu đăng ký cho exe này) → thoát.
- MainForm đợt này (chưa CSDL): đầu trang (tên, phiên bản, môi trường, chế độ, địa chỉ nghe, trạng thái host); tab **Trạng thái**
  (6 vai trò, live/ready, giờ khởi động); tab **Nhật ký** (log trực tiếp từ `RecentLogProvider`, nút mở thư mục log); menu
  Ngôn ngữ VI/EN (đổi lúc chạy), Thoát. Tab cấu hình máy và form nghiệp vụ là phiếu sau.

### Gỡ Server Manager

- Xoá: `src/Tools/CmsAlarmNext.ServerManager/`, `src/Tools/CmsAlarmNext.ServerManager.Presentation/`,
  `tests/CmsAlarmNext.ServerManager.Tests/`, `tests/CmsAlarmNext.Server.IntegrationTests/ServerManagerSyncTests.cs` + tham chiếu
  Presentation trong csproj test tích hợp; 2 luật + 2 tham chiếu trong ArchitectureTests; 3 project trong `CmsAlarmNext.sln`;
  dòng `Serilog.Extensions.Logging`, `Microsoft.Extensions.Logging.Abstractions` trong `Directory.Packages.props`
  (giữ `System.ServiceProcess.ServiceController` — G1-S6 dùng). Các dòng này do luồng A thêm, chưa vào `main` → xoá không gây
  xung đột gộp; ghi rõ trong phiếu (ngoại lệ "chỉ thêm dòng").
- Giữ: G1-S1 (`ServerLogging`, `SystemInfo`, `/api/v1/system/info`), `ServerIdentity`.
- Phần dùng lại ở G1-S6 lấy từ lịch sử git `7ca8e8a`: `WindowsServiceControl` (chờ trạng thái, mã Win32, hết giờ = Không rõ),
  luật đối soát lệnh chưa xác nhận.

### Tài liệu

- ADR mới `docs/adr/0009-server-hai-che-do.md` — "Thay cho 0008": một exe hai chế độ (WinForms + Windows Service), cấu hình
  nghiệp vụ ở cả giao diện Server và WPF (chung UseCase). Không sửa ADR 0008.
- `docs/Ke-hoach-server-hai-che-do.md` (kế hoạch này trong repo); `docs/Ke-hoach-server-manager.md` → `docs/lich-su/` kèm dòng "đã thay".
- `docs/Lo-trinh-trien-khai.md`: G1-S2 ghi "đã bỏ (ADR 0009)", thêm G1-S3…S6 + phiếu sau G1-A2 "form Directory trong giao diện
  Server"; ghi chú G1-B5 dùng chung UseCase; dòng sở hữu luồng A bỏ thư mục Manager; thứ tự luồng A.
- `docs/Cau-truc-Server-chi-tiet.md`: D1 (một chương trình, hai chế độ), D5/§5.3 (trình hướng dẫn lần đầu ở giao diện Server),
  D8 (trạng thái + gói hỗ trợ ở giao diện Server), §3 thư mục `Ui/`, §5.2 thiết lập service cho bộ cài (tự động-trễ, LocalSystem,
  Recovery 60 s/60 s/300 s reset 1 ngày + `failureflag 1`, dừng Server giao diện trước khi chép tệp).
- `docs/Cau-truc-du-an-cms-alarm-next.md` (cây thư mục, bảng công nghệ), `docs/README.md` (chỉ mục).
- `CLAUDE.md` (chỉ thêm / sửa đúng dòng): bảng thành phần (Server có giao diện WinForms), cách chạy dev
  (`dotnet run …` = giao diện; `-- --headless` = console; luồng B: `-- --headless --urls http://localhost:5081`),
  gotcha Serilog `AddSerilog()` lấn bộ lọc (bài học G1-S1).

## Phiếu (luồng A, `lane/a`, mỗi phiếu commit riêng sau tự kiểm)

| Mã | Việc | Tự kiểm chính |
|---|---|---|
| **G1-S3** | Gỡ Server Manager + toàn bộ tài liệu ở mục trên (ADR 0009, kế hoạch, lộ trình, cấu trúc, CLAUDE.md) | `build.ps1` xanh; `git diff --stat` chỉ tệp kể trên; không còn tham chiếu `ServerManager` (`grep`) |
| — | **Chủ dự án gộp `main` vào `lane/a`** (điểm đồng bộ, lộ trình mục 4) | `build.ps1` xanh sau gộp |
| **G1-S4** | Khung hai chế độ: spike WinForms trong project Web (build + designer mở được trong VS 2026); `Program.Main` + `ServerApplication`; `ServerMode`; `SingleInstanceGuard` + hosted service; headless + `AttachConsole`; log `shared`; manifest Debug/Release; launchSettings (Giao diện / Headless); luật kiến trúc | Unit test `ServerMode`, guard (giành/nhả khác luồng, bản thứ hai bị chặn, mutex bỏ lại giành được); test tích hợp hiện có vẫn xanh (WAF không mở cửa sổ); test thứ tự: hosted service guard chạy trước vai trò; chạy `--headless` thấy log console, bản thứ hai cùng worktree bị chặn, luồng khác tên mutex khác |
| **G1-S5** | MainForm: trạng thái, nhật ký trực tiếp, khay, X ẩn xuống khay, thoát có xác nhận + form chờ, VI/EN lúc chạy; `ServerRuntime`, `RecentLogProvider` | Unit test `ServerRuntime`, `RecentLogProvider` (giới hạn N, nhiều luồng); F5 trong VS: cửa sổ + khay, khởi động lỗi trùng cổng hiện trên cửa sổ; đọc chữ VI/EN bằng UI Automation; chủ dự án xem bố cục |
| **G1-S6** | Chuyển giao với service: mở giao diện khi service chạy → "Dừng service và mở giao diện / Đóng" + form chờ; thoát → chạy lại service nếu đăng ký cho exe này; `WM_ENDSESSION`; `--service-control`, `--startup=none\|service` (đăng ký sc.exe như VMS) | Unit test luật chuyển giao; **phần chạy service thật cần chủ dự án cho phép** đăng ký service thử tên riêng (hoặc làm trên máy ảo) — không đụng service `CMSAlarmNext` của máy dev |
| Sau | Tab cấu hình máy (cổng, vai trò tuỳ chọn); form Directory trong giao diện Server sau G1-A2; Monitor khay; bộ cài (GĐ2, luồng B) gọi `--startup=service` | — |

Thứ tự: G1-S3 → (chủ dự án gộp `main`) → G1-S4 → G1-S5 → G1-S6. Các phiếu chạm cùng tệp nên làm tuần tự, không tách phiên song song.
Hết đợt: Codex review (`docs/reviews/<ngày>-server-hai-che-do/`) → sửa P0/P1 → chủ dự án nghiệm thu.

## Rủi ro / spike

- WinForms trong project `Microsoft.NET.Sdk.Web` (global using trùng, designer VS) — spike đầu G1-S4, có phương án tách project.
- `WinExe` + `AttachConsole` cho `dotnet run -- --headless` (Ctrl+C có dừng đúng) — spike G1-S4.
- Serilog `shared: true` còn ghi BOM không — test G1-S1 sẽ báo; nếu mất BOM thì chấp nhận hoặc tự ghi BOM khi tạo tệp.
- Thứ tự hosted service trước Kestrel ở .NET 10 — có test ở G1-S4.
- Không kiểm được trên máy dev nếu không có phép: service thật dưới SCM, Recovery, preshutdown, chuyển giao, đăng xuất Windows.

## Kiểm tra cuối đợt

- `.\build.ps1` xanh (gồm khoá VI/EN), test mới + test cũ; ArchitectureTests có luật lõi không phụ thuộc WinForms.
- F5 trong Visual Studio 2026 (profile "Giao diện"): cửa sổ trạng thái, khay, nhật ký, đổi VI/EN, thoát có xác nhận.
- `dotnet run --project src\Server\CmsAlarmNext.Server -- --headless`: log console, `/api/v1/system/info` trả đúng; chạy bản
  thứ hai cùng worktree bị chặn; `%ProgramData%\CMSAlarmNext` không được tạo khi dev.
