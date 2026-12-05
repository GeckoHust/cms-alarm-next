# Cấu trúc dự án CMS Alarm Next

> Ngày: 2026-11-20 (cập nhật: Server kết nối trực tiếp thiết bị, đổi "Edge" → "Device Gateway") · Trạng thái: **đề xuất, chờ chủ dự án duyệt**
> Mục đích: chốt **khung** repo — project, thư mục, quy tắc phụ thuộc, quy ước. Chưa có nghiệp vụ chi tiết.
> Chi tiết Server: [Cau-truc-Server-chi-tiet.md](Cau-truc-Server-chi-tiet.md). Lý do 6 vai trò: [Tu-van-cau-truc-Server-doi-chieu-hang.md](Tu-van-cau-truc-Server-doi-chieu-hang.md).

---

## 1. Nguyên tắc

1. **Một Server, 6 vai trò, một tiến trình** (đã chốt): Directory, Device Gateway, Event & Alarm, Notification & Integration, Media,
   Client Gateway. Không microservice, không broker trung gian — on-prem, chạy được trên một máy nhỏ.
2. **Server kết nối trực tiếp thiết bị** (đã chốt): vai trò Device Gateway mở kết nối Modbus TCP tới từng bộ ADAM, **không có thiết bị
   hay máy trung gian**. "Device Gateway" là phần code trong Server, không phải phần cứng.
3. **Logic báo động thuần**: không phụ thuộc CSDL, ASP.NET → test được bằng unit test.
4. **Một repo, một version** cho Server, Desktop, Web, App (phát hành cùng nhau). Riêng giữa các server liên kết có thể
   lệch bản: hợp đồng `/federation` có version riêng, hỗ trợ N / N−1 (ADR 0008).
5. **Không client nào chạm CSDL**: Desktop WPF, web Node.js, app Flutter chỉ đi qua REST + SignalR của Server
   (bản cũ: Client đọc thẳng CSDL — không lặp lại).
6. Quyết định kiến trúc ghi thành **ADR** (`docs/adr/`), mỗi quyết định một tệp ngắn.

**Công nghệ đã chốt (chủ dự án, 2026-11-20):**

| Thành phần | Công nghệ |
|---|---|
| Server (gồm Device Gateway) | .NET 10 |
| Client chính (trực ban + cấu hình) | **WPF .NET 10**, MVVM + DI |
| Web (xem từ xa, quản trị nhẹ) | **Node.js** — giao diện + BFF, gọi API Server, không truy cập CSDL; **tuỳ chọn** khi cài |
| App mobile (khách hàng) | **Flutter** |
| CSDL | PostgreSQL |

## 2. Cây thư mục

Tổ chức project: **3 project Server, vai trò là thư mục** (đã chốt 2026-11-20).

```
cms-alarm-next/
├─ CmsAlarmNext.sln
├─ global.json                         SDK .NET 10
├─ Directory.Build.props               Version chung, Nullable, LangVersion, TreatWarningsAsErrors, Company
├─ Directory.Packages.props            Version NuGet tập trung (Central Package Management)
├─ .editorconfig  .gitignore  .gitattributes (CRLF cho .cs/.csproj/.sln)
├─ build.ps1                           restore + build + test (.NET) + lint/test (web, mobile)
├─ CLAUDE.md  AGENTS.md  README.md
│
├─ src/
│  ├─ Server/
│  │  ├─ CmsAlarmNext.Core/                   net10.0          Logic thuần theo vai trò: Directory/, EventAlarm/, Notification/, Media/,
│  │  │                                                        Common/, Ports/ (interface). Mỗi vai trò: Model/ + UseCases/
│  │  ├─ CmsAlarmNext.Infrastructure/         net10.0          EF Core + Npgsql, outbox, SMS/Email/Zalo/FCM, MQTT ra broker ngoài, BDTT,
│  │  │                                                        VMS Pro/Core client, token
│  │  └─ CmsAlarmNext.Server/                 net10.0-windows  Host: Roles/, Endpoints/, Hubs/, Workers/, Health/, Setup/ — Windows Service
│  │
│  ├─ DeviceGateway/                                           Vai trò [2] — Server nạp trực tiếp, không chạy riêng
│  │  ├─ CmsAlarmNext.DeviceGateway.Abstractions/  net10.0     SDK driver: IDeviceDriver, DriverSignal (PointSnapshot / PanelEvent /
│  │  │                                                        Telemetry), DeviceCommand, CommandResult, hồ sơ thiết bị
│  │  ├─ CmsAlarmNext.DeviceGateway.Core/          net10.0     ConnectionWorker (mỗi thiết bị/kết nối một worker), ChangeDetector,
│  │  │                                                        lần đọc nền, debounce, thực thi lệnh, áp cấu hình theo kết nối
│  │  ├─ CmsAlarmNext.DeviceGateway.Drivers.Adam/  net10.0     Modbus TCP viết mới (ADAM-6060 trước)
│  │  ├─ CmsAlarmNext.DeviceGateway.Drivers.Legacy/ net10.0-windows  Adapter IDeviceSource + DLL SilverSea (Adam, Korenix, Lilin…)
│  │  └─ CmsAlarmNext.DeviceGateway.Drivers.<Hãng>/ net10.0    Driver chép từ repo cũ (Risco, Genio, Redscan…), mỗi họ một project
│  │
│  ├─ Shared/
│  │  └─ CmsAlarmNext.MapView/                net10.0          Bản đồ dùng chung Server UI (WinForms) và Desktop (WPF): cảnh, kiểu trạng thái, bấm chọn,
│  │                                                           công cụ sửa; mỗi bên chỉ cài IMapCanvas (Ke-hoach-ban-do.md)
│  │
│  ├─ Clients/
│  │  ├─ CmsAlarmNext.Client.Sdk/             net10.0          Client .NET cho REST + SignalR (sinh từ OpenAPI + lớp bọc phiên, tự kết nối lại)
│  │  ├─ CmsAlarmNext.Desktop.Presentation/   net10.0          ViewModel, service giao diện dạng interface — KHÔNG tham chiếu WPF
│  │  └─ CmsAlarmNext.Desktop/                net10.0-windows  WPF: XAML, resx VI/EN, video (mpv / VMS Core), âm thanh báo động, đa màn hình
│  │
│  └─ Tools/
│     ├─ CmsAlarmNext.Migrator/               net10.0          Nhập cấu hình + lịch sử từ MONITORINGDB (SQL Server / PostgreSQL cũ)
│     └─ CmsAlarmNext.DeviceProbe/            net10.0-windows  Chạy thử driver độc lập với thiết bị thật (không cần Server)
│
├─ web/                                Node.js (TypeScript) — npm, Node LTS (máy dev: v26.4.0)
│  ├─ src/server/                      BFF: đăng nhập (cookie httpOnly), chuyển tiếp REST/SignalR tới Server, phục vụ giao diện
│  ├─ src/client/                      Giao diện
│  ├─ src/api/                         Client TS sinh từ OpenAPI — KHÔNG sửa tay
│  └─ locales/vi.json, en.json
│
├─ mobile/                             Flutter (Dart) — app khách hàng
│  ├─ lib/                             features/, core/, api/ (sinh từ OpenAPI — KHÔNG sửa tay)
│  └─ lib/l10n/app_vi.arb, app_en.arb
│
├─ tests/
│  ├─ CmsAlarmNext.Core.Tests/                 rule engine, vòng đời vụ báo động, loại vùng, phân quyền (fail-closed)
│  ├─ CmsAlarmNext.DeviceGateway.Tests/        change detection, lần đọc nền, debounce, kết nối lại, adapter driver (driver giả)
│  ├─ CmsAlarmNext.Desktop.Presentation.Tests/ ViewModel (không cần WPF)
│  ├─ CmsAlarmNext.Server.IntegrationTests/    API + PostgreSQL thật (Testcontainers hoặc PostgreSQL 18 cục bộ)
│  └─ CmsAlarmNext.ArchitectureTests/          kiểm quy tắc mục 3 (NetArchTest) — build đỏ nếu vi phạm
│
├─ lib/silversea/                      DLL độc quyền cho DeviceGateway.Drivers.Legacy + README (nguồn, phiên bản) → repo PRIVATE
├─ deploy/
│  ├─ installer/                       Inno Setup: bộ cài Server (Server + PostgreSQL kèm theo + VMS Core/web tuỳ chọn) và bộ cài Desktop
│  │                                   (ignoreversion, AppVersion khớp Directory.Build.props). App Flutter phát hành qua store
│  └─ scripts/                         cài/gỡ Windows Service, tạo DB, sao lưu
├─ docs/
│  ├─ adr/                             0001-mot-server-6-vai-tro.md, 0002-ket-noi-truc-tiep-thiet-bi.md, 0003-chi-postgresql.md …
│  ├─ reviews/  tasks/                 theo quy trình Claude↔Codex (chép khung từ repo cũ)
│  └─ Tu-van… / Ke-hoach… / Cau-truc…  (chép từ repo cũ)
└─ spikes/                             Mã thử nghiệm bỏ đi được, không tham chiếu từ src/
```

- Mọi project Device Gateway là `net10.0`, trừ `Drivers.Legacy` (`net10.0-windows`, vì DLL SilverSea). Không còn `netstandard2.0` /
  phương án Edge `net48` — chúng chỉ cần khi Edge chạy tách trên máy khác.
- Không còn project `Contracts`: mã sự kiện chuẩn nằm trong `Core`, kiểu tín hiệu và lệnh thiết bị nằm trong `DeviceGateway.Abstractions`.

## 3. Quy tắc phụ thuộc

```
Server:          Server ──► Infrastructure ──► Core
                 Server ──► DeviceGateway.Core ──► DeviceGateway.Abstractions
                 Server ──► DeviceGateway.Drivers.* ──► DeviceGateway.Abstractions
                 Core   ──► DeviceGateway.Abstractions        (chỉ kiểu tín hiệu / lệnh)

Desktop:         Desktop ──► Desktop.Presentation ──► Client.Sdk

Cấm:             Core.*.Model → Core.*.UseCases / Core.Ports / bất kỳ hạ tầng nào (giữ luật thuần)
                 Core → EF Core / Npgsql / ASP.NET / MQTTnet
                 DeviceGateway.* → Core / Infrastructure   (Device Gateway không biết nghiệp vụ, không đọc CSDL)
                 DeviceGateway.Drivers.* → DeviceGateway.Core
                 Vai trò A đọc bảng của vai trò B          (chỉ qua interface trong Core.Ports hoặc hàng đợi)
                 Desktop.* / Client.Sdk → Core / Infrastructure / Server / DeviceGateway   (client chỉ đi qua API)
                 Desktop.Presentation → WPF
                 web/, mobile/ → PostgreSQL;  gọi Server chỉ qua client sinh từ OpenAPI
```

**Hợp đồng API là OpenAPI do Server sinh ra** (`/openapi/v1.json`), một nguồn cho 3 client: C# (`Client.Sdk`), TypeScript (`web/src/api`),
Dart (`mobile/lib/api`). `build.ps1` sinh lại cả ba khi API đổi → client nào lệch sẽ lỗi biên dịch ngay.

**Realtime:** SignalR có client chính thức cho .NET và JavaScript; **Dart chỉ có thư viện cộng đồng** (`signalr_netcore`).
App Flutter: báo động tới qua **push (FCM/APNs)**, SignalR chỉ dùng khi app đang mở; cần thử thư viện Dart trước khi dựa vào.

`ArchitectureTests` kiểm các quy tắc này mỗi lần build.

## 4. Vai trò và module

| Vai trò | Module (thư mục trong `Core` / `Infrastructure`) |
|---|---|
| [1] Directory | Sites (khách hàng, địa điểm, khu vực, lịch, danh bạ), Devices (cấu hình kết nối/thiết bị/điểm, hồ sơ thiết bị, walk test), Zones, Identity, Licensing, Audit, Maps (sơ đồ ảnh, bản đồ địa lý, hàng rào — chuyển từ [5] Media: vai trò luôn bật, `Ke-hoach-ban-do.md` B1) |
| [2] Device Gateway | Project `DeviceGateway.*` |
| [3] Event & Alarm | Events, Alarms (rule engine, vòng đời, leo thang, kịch bản xử lý), Arming, Supervision, Reports |
| [4] Notification & Integration | Notifications (outbox, SMS/Email/Zalo/push), Credentials (thẻ, đầu đọc), Integrations (MQTT ngoài, BDTT, REST tương thích bản cũ, bảng LED, điều khiển đèn) |
| [5] Media | Video (camera, VMS Pro / VMS Core, clip báo động) |
| [6] Client Gateway | Endpoints, Hubs, xác thực, phân quyền |
| [7] Federation (tuỳ chọn, chưa triển khai) | Site từ xa: đồng bộ kéo, thao tác qua server onsite (ADR 0008) |

Thao tác có luật (sự kiện, ARM/DISARM, nhận/đóng báo động, walk test): `Model/` + `UseCases/` đầy đủ, có test kịch bản.
CRUD cấu hình đơn giản (camera, người dùng, sơ đồ): endpoint gọi thẳng service đọc/ghi, chỉ giữ kiểm quyền chung.

## 5. Quy ước chung

| Hạng mục | Quy ước |
|---|---|
| Tên | Namespace = tên project + thư mục; identifier tiếng Anh; comment nghiệp vụ, log, commit message tiếng Việt |
| CSDL | PostgreSQL duy nhất; tên bảng/cột `snake_case` chữ thường; `bigint identity`, `timestamptz`; EF Core migrations, phát hành bằng script `--idempotent` |
| Cấu hình | `appsettings.json` chỉ chứa kết nối CSDL, cổng, vai trò; override tại `%ProgramData%\CMSAlarmNext\config\`; cấu hình nghiệp vụ nằm trong CSDL; secret không nằm trong repo |
| Log | Serilog, tệp tại `%ProgramData%\CMSAlarmNext\logs\`, kèm mã vai trò + context (siteId, deviceId, alarmId) |
| API | REST `/api/v1/...`, OpenAPI là nguồn sinh client; realtime qua SignalR hub `/hubs/...` |
| Thời gian | Lưu UTC (`timestamptz`), hiển thị theo múi giờ địa điểm; máy chủ bắt buộc đồng bộ NTP |
| Song ngữ | VI + EN, **3 bộ**: resx (Desktop), `web/locales/*.json`, `mobile/lib/l10n/*.arb`. Server trả **mã lỗi**, client dịch. Chữ dùng chung → thêm khoá vào **cả 3 bộ**; `build.ps1` kiểm khoá thiếu |
| Desktop | MVVM (CommunityToolkit.Mvvm) + `Microsoft.Extensions.Hosting` DI; cập nhật UI qua binding / `Dispatcher.InvokeAsync`; không `.Result`/`.Wait()` trên UI thread |
| Web | TypeScript strict, ESLint; BFF giữ token Server, trình duyệt chỉ có cookie httpOnly |
| Mobile | Flutter stable, `flutter analyze` + `flutter test`; khoá bí mật không nhúng trong app |
| Test | Logic báo động có test kịch bản; tích hợp chạy PostgreSQL thật, không mock CSDL |
| Version | Một version trong `Directory.Build.props`; `package.json`, `pubspec.yaml` và bộ cài lấy cùng giá trị qua `build.ps1` |

## 6. Bước tạo khung (khi được duyệt)

1. `git init` repo `D:\My Projects\Github\cms-alarm-next` (không remote, không push).
2. Tạo các tệp gốc (mục 2) + solution + **tất cả project ở mục 2** với một lớp/thư mục giữ chỗ, đúng target framework và tham chiếu theo mục 3.
   `DeviceGateway.Drivers.<Hãng>` chưa tạo (tạo khi chép driver). Server có sẵn 6 lớp đăng ký vai trò (rỗng) trong `Roles/`.
   Desktop: cửa sổ trống + DI + resx VI/EN chạy được. `web/`: khung Node.js TypeScript bằng npm. `mobile/`: khung Flutter —
   **máy dev chưa cài Flutter SDK**, cần cài trước (hoặc tạm để thư mục trống + README).
3. `ArchitectureTests` có sẵn các luật mục 3; mỗi project test có một test mẫu.
4. ADR: một Server 6 vai trò; Server kết nối trực tiếp thiết bị (Device Gateway trong tiến trình); chỉ PostgreSQL; 3 project Server;
   WPF client chính; web Node.js BFF + app Flutter.
5. Chép `docs/` liên quan từ repo cũ; `CLAUDE.md` mới chỉ chứa quy trình + quy ước của bản mới.

**Kiểm tra:** `.\build.ps1` xanh (build + test .NET, `npm run build` + lint web, `flutter analyze` nếu đã cài); Server chạy được với 6 vai trò rỗng
và trả `/health/ready`; Desktop mở được cửa sổ trống; `git status` sạch sau build; `.cs` là CRLF.
**Không làm:** thực thể nghiệp vụ, schema CSDL, API thật, driver thật — để giai đoạn sau.

## 7. Quyết định đã chốt

Chủ dự án chốt (2026-11-20): Server .NET 10 với 6 vai trò trong một tiến trình; Server kết nối trực tiếp ADAM qua TCP (không thiết bị trung gian);
client chính WPF; web Node.js (giao diện + BFF); app Flutter; PostgreSQL; **3 project Server** `Core` / `Infrastructure` / `Server`
(vai trò, module là thư mục); **`web/` và `mobile/` chung repo**; khung web **Fastify (BFF) + React/Vite**; bộ cài **tự cài PostgreSQL kèm theo**
khi máy chưa có.

Câu hỏi còn mở (không chặn việc dựng khung): xem [Review-ke-hoach-cms-alarm-next.md](Review-ke-hoach-cms-alarm-next.md) mục 6.
