# Kế hoạch — Server Manager (giao diện của phần mềm Server)

> **ĐÃ THAY (2026-11-21):** chủ dự án chọn Server hai chế độ theo cách VMS.Server, bỏ Server Manager — xem
> `../Ke-hoach-server-hai-che-do.md` và ADR 0009. Tài liệu này chỉ còn giá trị lịch sử; G1-S1 (log tệp, `/api/v1/system/info`) vẫn dùng.

> Ngày: 2026-11-20 · Luồng A (`lane/a`) · Người lập: Claude · Trạng thái: **chủ dự án đã duyệt 2026-11-20 (SM-1…SM-6)**
> Yêu cầu chủ dự án (2026-11-20): "Triển khai tiếp phần server, tập trung giao diện quản lý trước" → chốt qua hỏi đáp:
> **giao diện của phần mềm Server**, dạng **ứng dụng desktop Server Manager**; **chưa dùng CSDL** ở bước này (D5 hoãn).

---

## 1. Mục tiêu

Server mới chạy dạng Windows Service, không có cửa sổ (bản cũ có `MainForm` trên máy Server). Cần một ứng dụng desktop cài cùng Server
để kỹ thuật / quản trị **quản lý phần mềm Server trên chính máy chủ** — kiểu Milestone Server Configurator, Genetec Server Admin:

| Tab | Chức năng |
|---|---|
| Trạng thái | Service `CMSAlarmNext`: đã cài / đang chạy / đã dừng / đang chuyển; phiên bản Server; `/health/live`, `/health/ready`; 6 vai trò bật/tắt; cổng |
| Điều khiển | Khởi động / Dừng / Khởi động lại service |
| Cấu hình máy | Cổng nghe, bật/tắt vai trò tuỳ chọn ([4], [5]), mở OpenAPI khi chạy thật — ghi `%ProgramData%\CMSAlarmNext\config\appsettings.json` |
| Log | Danh sách tệp log theo ngày, xem N dòng cuối, mở thư mục log |
| Hỗ trợ | "Xuất gói hỗ trợ": log, phiên bản, cấu hình **đã che bí mật**, tình trạng → `.zip` trong `%ProgramData%\CMSAlarmNext\support\` |

**Dùng được cả khi Server đang dừng hoặc cấu hình sai** — lý do chọn desktop thay vì trang web do Server phục vụ.

**Ngoài phạm vi kế hoạch này:** cấu hình chuỗi kết nối CSDL + nút "Kiểm tra kết nối" (làm sau G1-A1, cần khoá cấu hình và mã hoá DPAPI
do G1-A1 chốt); đăng nhập / phân quyền (G1-A6); cài / gỡ service (bộ cài GĐ2, luồng B); quản lý khách hàng/thiết bị (G1-A2 + WPF G1-B5).

## 2. Quyết định cần chủ dự án duyệt

| Mã | Quyết định | Đề xuất | Đánh đổi |
|---|---|---|---|
| SM-1 | Vị trí project | `src/Tools/CmsAlarmNext.ServerManager/` (WPF) + `src/Tools/CmsAlarmNext.ServerManager.Presentation/` (ViewModel, không WPF), test `tests/CmsAlarmNext.ServerManager.Tests/` — **thuộc luồng A** | Đặt trong `src/Server/` sẽ phá quy ước "3 project Server" (ADR 0004); `src/Clients/` là của luồng B |
| SM-2 | Quyền Windows | Chạy `asInvoker`; khi chưa có quyền quản trị: nút điều khiển service và lưu cấu hình bị khoá, có nút "Chạy với quyền quản trị" (mở lại bằng `runas`) | `requireAdministrator` đơn giản hơn nhưng hỏi UAC mỗi lần mở, kể cả chỉ để xem trạng thái; khi dev không cần quyền quản trị |
| SM-3 | Kéo phần **log tệp (Serilog)** của G1-A1 lên trước (phiếu G1-S1) | Đồng ý — không cần CSDL, tab Log cần Server có log tệp | G1-A1 còn lại chỉ phần CSDL |
| SM-4 | Thêm gói NuGet | `Serilog.AspNetCore`, `Serilog.Sinks.File` (Server + Manager); `System.ServiceProcess.ServiceController` 10.0.12 (Manager). Version Serilog chốt khi làm: bản ổn định ≥ 2 tuần | Tự viết log tệp thì tốn công và kém tin cậy hơn |
| SM-5 | Điều chỉnh nguyên tắc D8 (`Cau-truc-Server-chi-tiet.md` mục 2) | "Xuất gói hỗ trợ" đặt ở **Server Manager** (cần đọc tệp log/cấu hình trên máy chủ); WPF trực ban chỉ xem tình trạng qua API | WPF ở máy trực khác không đọc được tệp trên máy chủ |
| SM-6 | Endpoint mới `GET /api/v1/system/info` (phiên bản, môi trường, tên máy, thời điểm khởi động UTC) | Mở như `/api/v1/system/roles` hiện có; G1-A6 quyết định yêu cầu đăng nhập hay chỉ cho localhost cho cả nhóm `/api/v1/system/*` | Lộ phiên bản cho người trong mạng nếu Server nghe LAN trước G1-A6 (mặc định chỉ `localhost`) |

## 3. Thiết kế

### 3.1 Project và phụ thuộc

```
CmsAlarmNext.ServerManager (net10.0-windows, WPF)        View/XAML, resx VI/EN, cài đặt dùng API Windows:
   │                                                      WindowsServiceControl (ServiceController), ElevationService (runas)
   └─► CmsAlarmNext.ServerManager.Presentation (net10.0)  ViewModel + interface + logic thuần test được:
                                                          MachineConfigStore (đọc/ghi JSON), RoleCatalog, LogFileReader,
                                                          SupportPackageBuilder (che bí mật), ServerStatusClient (HTTP)
```

- Manager **không** tham chiếu `Core` / `Infrastructure` / `Server` / `DeviceGateway` — chỉ đi qua HTTP của Server, tệp cấu hình, tệp log
  và Service Control Manager. Thêm luật vào `ArchitectureTests` (chỉ thêm dòng). `Presentation` không tham chiếu WPF.
- Thông tin phải khớp Server nhưng không tham chiếu được (tên service `CMSAlarmNext`, đường dẫn cấu hình máy, danh mục vai trò + cờ tuỳ chọn,
  khoá cấu hình `Urls` / `Roles:*` / `OpenApi:Enabled`) → khai báo trong Manager + **test đồng bộ** trong `Server.IntegrationTests`
  (tham chiếu cả hai, so với `ServerRoles.All`, `MachineConfiguration.FilePath`, …). Đổi một bên mà quên bên kia → test đỏ.

### 3.2 Đường dẫn: chạy thật và khi dev

| | Chạy thật (mặc định) | Dev (`--dev` / profile `Dev`) |
|---|---|---|
| Cấu hình máy | `%ProgramData%\CMSAlarmNext\config\appsettings.json` | `<worktree>\.run\config\appsettings.json` |
| Log Server | `%ProgramData%\CMSAlarmNext\logs\` | `<worktree>\.run\logs\` |
| Gói hỗ trợ | `%ProgramData%\CMSAlarmNext\support\` | `<worktree>\.run\support\` |
| Địa chỉ Server | đọc `Urls` từ cấu hình máy, mặc định `http://localhost:5080` | `http://localhost:5080` (luồng B: 5081) |

Dev **không** đọc/ghi `%ProgramData%` (lộ trình mục 4: tài nguyên chung hai luồng). `<worktree>` = thư mục cha gần nhất có `CmsAlarmNext.sln`.
Server (G1-S1) dùng cùng quy tắc: Development ghi log vào `<worktree>\.run\logs\`, Testing không ghi log tệp.

### 3.3 Hành vi quan trọng

| Tình huống | Xử lý |
|---|---|
| Hỏi trạng thái | Vòng hỏi 2 s, mỗi lần HTTP hết giờ 2 s, không chồng lần hỏi; service chưa cài → "Chưa cài service", khoá nút điều khiển |
| Server không trả lời HTTP nhưng service "Đang chạy" | Hiện "Đang chạy — không phản hồi" (không coi là đã dừng) |
| Lệnh Dừng / Khởi động hết 30 s chưa tới trạng thái đích | **Không rõ** — hiện "Chưa xác nhận, đang chờ", tiếp tục hỏi trạng thái thật; không báo thất bại (quy tắc "Unknown") |
| Lỗi quyền / service lỗi khi khởi động | Hiện thông báo song ngữ + mã lỗi Win32, ghi log Manager |
| Lưu cấu hình | Kiểm hợp lệ (cổng 1–65535; cảnh báo cổng đang bị chương trình khác dùng); **giữ nguyên khoá không biết** trong tệp; ghi tệp tạm cùng thư mục rồi `File.Replace` + giữ `appsettings.json.bak`; nhắc "Khởi động lại service để áp dụng" (Server đọc cấu hình lúc khởi động) |
| `Urls` có nhiều địa chỉ / HTTPS (D4 chưa chốt) | Chỉ sửa cổng khi `Urls` là một địa chỉ `http://host:port`; trường hợp khác hiện chỉ đọc, ghi chú "sửa trong tệp" |
| Đọc log đang được Server ghi | Mở `FileShare.ReadWrite`, đọc tối đa N dòng cuối (mặc định 500) từ cuối tệp, không nạp cả tệp |
| Gói hỗ trợ | Log ≤ 7 ngày gần nhất, cấu hình máy với giá trị của mọi khoá chứa `Password` / `Pwd` / `Secret` / `Token` / `Key` / `ConnectionString(s)` bị thay `***`; `info.json` (phiên bản Server + Manager, Windows, trạng thái service, vai trò, health) |
| Lỗi chưa bắt | Bắt toàn cục (`DispatcherUnhandledException`, `TaskScheduler.UnobservedTaskException`), ghi log Manager ở `%LocalAppData%\CMSAlarmNext\ServerManager\logs\` (ứng dụng tương tác, dữ liệu theo người dùng), hiện thông báo |
| Ngôn ngữ | VI mặc định, đổi VI/EN lúc chạy; mọi chữ trong resx `Strings.resx` + `Strings.en-US.resx` (`build.ps1` kiểm khoá) |
| Lệch phiên bản Manager ↔ Server | Hiện cảnh báo (một repo một version) |

## 4. Chia phiếu

Mỗi phiếu tạo thành `docs/tasks/<mã>.md` theo mẫu khi bắt đầu; tự kiểm đạt → commit vào `lane/a` theo CLAUDE.md mục "Commit".

### G1-S1 — Server: log tệp + `/api/v1/system/info`

- **Việc:** Serilog: tệp theo ngày UTF-8, giữ 30 ngày (số ngày đọc cấu hình `Logging:File:RetainedDays`), dòng log có mức + nguồn; vị trí theo bảng 3.2;
  Testing không ghi tệp. `GET /api/v1/system/info` (tên `GetSystemInfo`, tag `System`).
- **Được sửa:** `src/Server/CmsAlarmNext.Server/**` (thêm `ServerLogging.cs`, `SystemInfo.cs`, sửa `Program.cs`, csproj, `appsettings.json`),
  `Directory.Packages.props` (chỉ thêm dòng Serilog), `tests/CmsAlarmNext.Server.IntegrationTests/**`.
- **Tiêu chí:** test: vị trí log theo môi trường (Production → `%ProgramData%`, Development → `.run\logs`, Testing → không có sink tệp) kiểm qua
  hàm thuần, không dựng host Production (S1.2); `/api/v1/system/info` trả version khớp `Directory.Build.props`; OpenAPI có `GetSystemInfo`.
  Chạy dev: `dotnet run` → có tệp log trong `.run\logs\`, tiếng Việt đọc đúng.

### G1-S2 — Server Manager: khung + Trạng thái + điều khiển service

- **Việc:** 2 project + project test (SM-1), thêm vào `CmsAlarmNext.sln`; DI (`Microsoft.Extensions.Hosting`), bắt lỗi toàn cục + log Manager;
  cửa sổ chính 4 tab (Trạng thái làm đầy đủ, 3 tab còn lại để khung); thanh trên: trạng thái service + 3 nút; nút "Chạy với quyền quản trị";
  đổi VI/EN; `launchSettings.json` profile `Dev` (`--dev`).
- **Được sửa:** `src/Tools/CmsAlarmNext.ServerManager*/**` (mới), `tests/CmsAlarmNext.ServerManager.Tests/**` (mới),
  `CmsAlarmNext.sln` + `Directory.Packages.props` (chỉ thêm dòng), `tests/CmsAlarmNext.ArchitectureTests/DependencyRulesTests.cs` +
  csproj (chỉ thêm luật / tham chiếu), `tests/CmsAlarmNext.Server.IntegrationTests/**` (test đồng bộ 3.1 + tham chiếu Presentation).
- **Tiêu chí:** test ViewModel với `IServiceControl` / `IServerStatusClient` giả: chưa cài, đang chạy + HTTP lỗi, dừng hết giờ → "Không rõ" rồi
  về đúng trạng thái thật, không có quyền → nút khoá; test đồng bộ vai trò / đường dẫn / tên service; ArchitectureTests có luật Manager.
  Mở Manager `--dev` khi Server dev đang chạy → thấy 6 vai trò, health OK, phiên bản; tắt Server → "không phản hồi" trong ≤ 4 s.

### G1-S3 — Server Manager: Cấu hình máy + Log + Gói hỗ trợ

- **Việc:** 3 tab còn lại theo bảng 3.3.
- **Được sửa:** `src/Tools/CmsAlarmNext.ServerManager*/**`, `tests/CmsAlarmNext.ServerManager.Tests/**`.
- **Tiêu chí:** test `MachineConfigStore`: giữ khoá lạ, tệp chưa tồn tại, JSON hỏng (báo lỗi, không ghi đè), ghi nguyên tử + `.bak`;
  test che bí mật (khoá lồng nhau, mảng, chuỗi kết nối có `Password=`); test đọc N dòng cuối khi tệp đang mở ghi + tệp > 10 MB;
  chạy `--dev`: sửa cổng → tệp `.run\config\appsettings.json` đúng; xuất gói → zip mở được, không có bí mật.

### Sau các phiếu

- Cập nhật tài liệu (trong G1-S1, chỉ thêm dòng ở tệp dùng chung): `Lo-trinh-trien-khai.md` (thêm G1-S1..S3, ghi chú G1-A1 bớt phần log,
  thêm thư mục Manager vào cột luồng A), `Cau-truc-Server-chi-tiet.md` D8 (SM-5), `Cau-truc-du-an-cms-alarm-next.md` cây thư mục,
  ADR `0008-server-manager.md`.
- Codex review cả ba phiếu một lần (`docs/reviews/2026-11-2x-server-manager/`) → sửa P0/P1 → chủ dự án nghiệm thu.
- Ghi cho bộ cài (GĐ2, luồng B): chép Manager vào thư mục chương trình, tạo lối tắt Start Menu, cấp quyền ghi thư mục `config\` cho nhóm Administrators.

## 5. Bẫy

- Gotcha 1 (vai trò đọc trước `Build()`): Serilog cấu hình trước `Build()` → test dùng `UseSetting`, không `ConfigureAppConfiguration`.
- S1.2: test không dựng host Production (sẽ nạp cấu hình máy thật) — tách quy tắc ra hàm thuần như `ApiDocumentation`.
- `%ProgramData%` dùng chung hai luồng: Manager và Server khi dev chỉ dùng `.run\`.
- WPF: không `.Result` / `.Wait()` trên UI thread; vòng hỏi trạng thái chạy nền, cập nhật UI qua binding; huỷ vòng hỏi khi đóng cửa sổ.
- `ServiceController` phải `Dispose`; `WaitForStatus` chặn luồng → chạy ngoài UI thread.
- `TreatWarningsAsErrors` + `AnalysisLevel 10.0`: analyzer có thể báo `CA1416` (API chỉ Windows) trong project `net10.0` — giữ API Windows ở project WPF.
- Tệp `.cs/.csproj/.xaml/.resx/.json/.md`: CRLF; `build.ps1` không sửa.

## 6. Chưa kiểm được trong kế hoạch này

- Điều khiển service thật: máy dev chưa cài service `CMSAlarmNext` và chỉ phiếu bộ cài (GĐ2) được cài/gỡ service (lộ trình mục 4) →
  chỉ kiểm bằng `IServiceControl` giả; thử thật khi có bộ cài.
- Chạy thật với `%ProgramData%` và quyền quản trị: chỉ kiểm bằng `.run\` khi dev.
- Giao diện WPF: Claude chạy được bản `--dev` nhưng không tự chụp màn hình — chủ dự án xem bố cục VI/EN.
