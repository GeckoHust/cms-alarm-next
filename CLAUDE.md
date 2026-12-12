# CLAUDE.md — CMS Alarm Next

Hướng dẫn chung cho Claude Code và Codex khi làm việc trong repo này. Repo `cms_alarm_x64` (bản WinForms cũ) là repo **khác**, không sửa từ đây.

**Đọc trước khi làm:** quy tắc chung của chủ dự án (nạp tự động bên dưới) → tệp này → `tiendotrienkhai.md` (việc đang dở, chờ duyệt, chờ review —
nạp tự động bên dưới) → `docs/Lo-trinh-trien-khai.md` (làm gì, ai làm, thứ tự nào) → phiếu được giao trong `docs/tasks/`. Chỉ mục tài liệu: `docs/README.md`.
Tệp này được ưu tiên khi mâu thuẫn với quy tắc chung.

@docs/quy-tac-chung.md

@tiendotrienkhai.md

## Quy trình làm việc Claude ↔ Codex

### Chu trình bắt buộc cho công việc triển khai

**Yêu cầu → Phân tích → Kế hoạch → Duyệt → Code → Kiểm thử → Review → Sửa (nếu cần) → Kiểm thử lại / Review xác nhận → Hoàn tất.**

| Bước | Người thực hiện | Kết quả cần có |
|---|---|---|
| Yêu cầu | Chủ dự án | Mục tiêu và tiêu chí nghiệm thu; Claude hỏi rõ phần thiết yếu còn thiếu |
| Phân tích | Claude | Khảo sát code thật, luồng xử lý, ảnh hưởng và rủi ro |
| Kế hoạch | Claude | `docs/Ke-hoach-<chu-de>.md`: phương án, tệp dự kiến sửa, cách kiểm thử; việc nhỏ có thể dùng phiếu theo `docs/tasks/README.md` thay kế hoạch riêng |
| Duyệt | Chủ dự án | Chấp thuận phương án và phạm vi trước khi sửa code |
| Code | Claude mặc định | Triển khai đúng phạm vi đã duyệt; không sửa chồng tệp với Codex |
| Kiểm thử | Người triển khai | Chạy build/test và kiểm tra phù hợp; ghi bằng chứng, kết quả và phần chưa kiểm |
| Review | Codex mặc định | Đọc scope/ledger, ghi `codex-vN.md` theo `docs/reviews/README.md`; không sửa code/kế hoạch |
| Sửa | Người triển khai | Xác minh từng nhận xét, ghi ledger, đề xuất xử lý và chờ chủ dự án duyệt trước khi sửa |
| Kiểm thử lại / Review xác nhận | Người triển khai / người review | Kiểm tra bản sửa và ảnh hưởng liên quan; xác nhận các mục đã xử lý |
| Hoàn tất | Người triển khai báo cáo | Đạt tiêu chí nghiệm thu và điều kiện dừng review; nêu giới hạn kiểm chứng; chỉ commit theo mục "Commit", không push |

- Nếu review không có mục cần sửa, chuyển thẳng sang đánh giá điều kiện hoàn tất; không tạo bản sửa hoặc vòng review rỗng.
- Nếu còn lỗi cần sửa, quay lại bước Sửa → Kiểm thử lại → Review xác nhận. Áp dụng điều kiện dừng và giới hạn 3 vòng trong README review.
- Không tự bỏ bước review đối với công việc triển khai. Nếu chủ dự án chỉ yêu cầu phân tích, kế hoạch hoặc review thì dừng đúng phạm vi được giao.
- Khi chủ dự án giao Codex triển khai rõ ràng, Codex làm và tự kiểm, Claude review độc lập; ghi đúng người thực hiện trong phiếu và báo cáo.
- Không báo hoàn tất khi chưa đạt tiêu chí hoặc còn kiểm chứng bắt buộc chưa chạy; báo phần còn thiếu và lý do.

### Quy tắc thực hiện

- Trả lời tiếng Việt. Phân tích trước, trình bày phương án và chờ chủ dự án duyệt trước khi sửa code.
- Commit: **chỉ khi chủ dự án yêu cầu**, theo mục "Commit" bên dưới. Không push.
- Kế hoạch/phiếu đã được giao triển khai là phê duyệt trong phạm vi đó; không hỏi lại từng bước. Mở rộng phạm vi thì trình bày và chờ duyệt.
- Chỉ dùng Claude và Codex. Mặc định Claude phân tích, lập kế hoạch, triển khai và tự kiểm; Codex review độc lập.
- Review không sửa mã nguồn/kế hoạch. Xác minh từng nhận xét trên code thật; không lặp lại kết luận cũ khi thiếu bằng chứng mới.
- Không tự chạy app/test có thể phát báo động thật, gửi SMS/Email/Zalo/MQTT ra hệ thống thật, điều khiển thiết bị hoặc xóa/khôi phục CSDL.
  Xác định môi trường thử và xin phép hành động có tác động trước khi thực hiện.
- Không để Server mới và CMS cũ (hay tiện ích Advantech) **cùng kết nối một bộ ADAM**.
- Tài liệu này là nguồn kỹ thuật chung cho cả hai công cụ. Không sao chép quy tắc kỹ thuật sang AGENTS.md.
- **Bàn giao giữa hai tài khoản Claude:** bắt đầu, dừng giữa chừng hay xong một việc đều cập nhật `tiendotrienkhai.md` theo mục 1 của tệp đó
  (khối "Đang làm" ghi tệp đang sửa và bước tiếp theo), để tài khoản kia làm tiếp được mà không cần lịch sử trò chuyện.

### Commit (chủ dự án chốt 2026-11-21 — bỏ quy tắc nhánh luồng `lane/a` / `lane/b` của D3)

- Chủ dự án **tự quản lý nhánh và việc làm**. Claude **chỉ commit khi chủ dự án yêu cầu**, trên nhánh hiện tại; ghi tên nhánh
  (`git branch --show-current`) và hash commit khi báo kết quả.
- Commit sau khi tự kiểm đạt (build / test liên quan; có `build.ps1` thì chạy `.\build.ps1 -ChecksOnly`). Một việc: một hoặc vài commit theo bước logic.
- `git add` **từng đường dẫn** trong phạm vi phiếu, không `git add -A` / `git add .`; xem `git status` + `git diff --cached --stat` trước khi commit:
  không lẫn tệp ngoài phạm vi, không có bí mật (`*.local.json`, `*.pfx`, chuỗi kết nối thật).
- Message tiếng Việt: `<Mã phiếu>: <tóm tắt>`, thân ghi các thay đổi chính; kèm dòng ghi công `Co-Authored-By` mà Claude Code cung cấp.
- **Không:** push; `--force`, `--no-verify`, `--amend` commit đã có; `reset --hard`; xoá nhánh. Tạo / chuyển / gộp / rebase nhánh chỉ khi
  chủ dự án yêu cầu.
- Làm theo phiếu thì ghi hash commit vào mục "Kết quả" của phiếu.

## Tổng quan

**CMS Alarm Next** — phần mềm giám sát báo động thế hệ mới của SilverSea Software, thay cho CMS Alarm WinForms (`cms_alarm_x64`).
Thiết kế và lý do: `docs/Cau-truc-du-an-cms-alarm-next.md`, `docs/Cau-truc-Server-chi-tiet.md`,
`docs/Tu-van-cau-truc-Server-doi-chieu-hang.md`, quyết định: `docs/adr/`.

| Thành phần | Công nghệ | Thư mục |
|---|---|---|
| Server — 6 vai trò, một Windows Service | .NET 10, ASP.NET Core | `src/Server/`, `src/DeviceGateway/` |
| Client chính V2 (trực ban + cấu hình) — client cũ `CmsAlarmNext.Desktop` đã gỡ 2026-12-11, backup tag `backup/desktop-client-v1` | WPF .NET 10, MVVM | `src/Clients/CMSAlarmNext.Client*` |
| Web (xem từ xa, quản trị nhẹ) — tuỳ chọn | Node.js: Fastify (BFF) + React/Vite | `web/` |
| App khách hàng | Flutter | `mobile/` (chưa tạo khung — máy dev chưa có Flutter SDK) |
| CSDL | PostgreSQL | (giai đoạn 1) |

**6 vai trò Server:** [1] Directory · [2] Device Gateway (kết nối **trực tiếp** ADAM qua Modbus TCP, không thiết bị trung gian) ·
[3] Event & Alarm · [4] Notification & Integration · [5] Media · [6] Client Gateway. Mỗi vai trò **một tệp** `src/Server/CmsAlarmNext.Server/Roles/<Ten>Role.cs`,
tự đăng ký DI / worker / endpoint của mình — thêm dịch vụ cho vai trò không cần sửa `Program.cs` (việc của từng vai trò không sửa chung tệp).

## Build & test

```powershell
.\build.ps1                       # .NET restore/build/test + web (npm ci, lint, build, test) + mobile nếu có Flutter
.\build.ps1 -SkipWeb -SkipMobile  # chỉ .NET
dotnet test tests\CmsAlarmNext.ArchitectureTests   # chỉ luật phụ thuộc
```

- SDK khoá trong `global.json`: **10.0.4xx** (`rollForward: latestPatch`) — mọi máy / mọi tài khoản dùng cùng dải SDK. `AnalysisLevel` cố định `10.0`
  để SDK mới không tự thêm cảnh báo (`TreatWarningsAsErrors` bật cho mọi project .NET). Nâng SDK = phiếu riêng, sửa cả hai chỗ.
- Version gói NuGet chỉ khai báo ở `Directory.Packages.props`.
- Version sản phẩm duy nhất ở `Directory.Build.props` (`Version`, `FileVersion`); `web/package.json` phải khớp — `build.ps1` kiểm.
- `.\build.ps1 -ChecksOnly`: chỉ kiểm nhất quán (version, khoá VI/EN resx và web) — chạy nhanh trước khi báo xong phiếu.
- Chạy Server khi dev: `dotnet run --project src\Server\CmsAlarmNext.Server` (profile `Dev`, môi trường Development, `http://localhost:5080`).
  Chạy song song bản thứ hai thì thêm `--urls http://localhost:5081`. Khi dev/test (Development/Testing) Server **không** nạp cấu hình máy `%ProgramData%`
  (`MachineConfiguration`); test tích hợp dùng `TestingServerFactory`. Cổng chính thức chưa chốt (lộ trình, quyết định D4).

## Quy tắc phụ thuộc (ArchitectureTests kiểm mỗi lần build test)

- `Core` thuần: không EF Core / Npgsql / ASP.NET / MQTTnet, không Infrastructure/Server/DeviceGateway.Core/Drivers.
  Trong mỗi vai trò: `Model/` (luật) không phụ thuộc `UseCases/` và `Ports/`.
- `DeviceGateway.*` không biết nghiệp vụ, không đọc CSDL (không tham chiếu Core/Infrastructure/Server). Driver không tham chiếu `DeviceGateway.Core`.
- `Client.Sdk`, `CMSAlarmNext.Client.*` chỉ đi qua API: không tham chiếu Core/Infrastructure/Server/DeviceGateway. `CMSAlarmNext.Client.Presentation` không tham chiếu WPF.
- Web và mobile không chạm PostgreSQL; gọi Server qua client sinh từ OpenAPI.
- Vai trò không đọc bảng của vai trò khác — chỉ qua interface trong `Core/Ports` hoặc hàng đợi.

## Quy ước

- Identifier tiếng Anh; comment nghiệp vụ, log, commit message tiếng Việt.
- `.cs/.csproj/.props/.sln/.xaml/.resx/.ps1/.md/.json` (ngoài `web/`, `mobile/`): **CRLF**; `web/`, `mobile/`: LF (theo `.gitattributes`).
  `build.ps1` là UTF-8 **có BOM** (PowerShell 5.1 đọc sai tiếng Việt nếu thiếu).
- Chữ hiển thị: VI + EN, 3 bộ — resx (`src/Clients/CMSAlarmNext.Client/Resources/Strings*.resx`), `web/locales/*.json`,
  `mobile/lib/l10n/*.arb`. Chữ dùng chung phải thêm vào cả 3 bộ.
- Cấu hình máy: `%ProgramData%\CMSAlarmNext\config\appsettings.json` ghi đè `appsettings.json` đi kèm; tham số dòng lệnh ưu tiên cao nhất.
  Cấu hình nghiệp vụ nằm trong CSDL, không trong tệp.
- Thời gian lưu UTC (`timestamptz`). Không nối chuỗi SQL.
- Thêm gói npm: chọn bản đã phát hành ≥ 2 tuần, ghi version chính xác; cài với `--ignore-scripts`.

## Gotchas đã gặp

### 1. Vai trò Server được đọc TRƯỚC `builder.Build()`
**Triệu chứng:** test tắt vai trò bằng `ConfigureAppConfiguration` không có tác dụng.
**Nguyên nhân:** `ServerRoles.Resolve` chạy trước `Build()` để đăng ký DI theo vai trò; cấu hình thêm bằng `ConfigureAppConfiguration`
của `WebApplicationFactory` chỉ áp sau `Build()`.
**Cách xử lý:** test dùng `WithWebHostBuilder(b => b.UseSetting("Roles:Media", "false"))`. Khi chạy thật cấu hình đến từ tệp/tham số nên không bị.
**Phạm vi:** mọi cấu hình quyết định việc đăng ký DI.

### 2. DLL SilverSea (driver cũ) trong `lib/silversea/`
.NET Framework 4.5 x64, tham chiếu WinForms → `Drivers.Legacy` là `net10.0-windows` + `UseWindowsForms`. Nạp được trên .NET 10 nhưng
**chưa chạy thật với thiết bị**. Driver cổng COM cần thêm `System.IO.Ports`. Không thay DLL khi chưa hỏi; repo phải private.

### 3. NetArchTest kiểm theo kiểu đã biên dịch
Luật chỉ có tác dụng khi assembly đã có kiểu trong namespace liên quan (thư mục chỉ có `.gitkeep` thì luật đúng "rỗng").
Luật "không tham chiếu WPF" kiểm theo assembly tham chiếu, không theo namespace — `System.Windows.Input.ICommand` không thuộc WPF.

### 4. Hai tài khoản Claude trên cùng một máy
Chủ dự án tự phân việc và nhánh cho từng tài khoản; mỗi tài khoản dùng cổng và CSDL thử riêng; `%ProgramData%\CMSAlarmNext\`, Windows Service `CMSAlarmNext`
và bàn thử ADAM là tài nguyên chung — quy tắc chi tiết ở `docs/Lo-trinh-trien-khai.md` mục 3–4. Không sửa tệp ngoài phạm vi phiếu.
Ai đang sửa tệp nào, việc nào đang dở: `tiendotrienkhai.md` mục 3 — tệp đã có trong khối của tài khoản khác thì không sửa chồng.

### 5. Bin của Server bị khoá khi chủ dự án đang chạy
**Triệu chứng:** build / test lỗi MSB3021 / MSB3027 (không chép được DLL vào `bin`).
**Nguyên nhân:** chủ dự án thường mở 1–2 tiến trình `CmsAlarmNext.Server` + Visual Studio, khoá `bin/Debug` và `bin/Release`.
**Cách xử lý:** build / test với `--artifacts-path <thư mục tạm riêng>`; không dừng tiến trình của chủ dự án. Ảnh giao diện: test harness với
`CMS_UI_PREVIEW_DIR` (`DrawToBitmap`) hoặc PrintWindow riêng cửa sổ app — không chụp cả màn hình (chủ dự án làm việc trên cùng màn hình).
Sở thích giao diện `%LocalAppData%\CMSAlarmNext\server-ui.json` dùng chung với chủ dự án: lỡ đổi ngôn ngữ khi chạy thử thì trả lại.
**Phạm vi:** mọi việc build / chạy / chụp giao diện Server trên máy chủ dự án.

### 6. Giữ CRLF khi sửa tệp
`sed -i` của Git Bash bỏ `\r` (tệp thành LF); công cụ Write của Claude tạo tệp LF. Sửa tệp CRLF bằng công cụ Edit; tệp mới viết xong đổi sang CRLF
(`unix2dos`) và kiểm bằng `file`. Áp cho mọi tệp CRLF theo mục "Quy ước".

### 7. Xuất lại PNG đang được trình xem giữ mở
**Triệu chứng:** harness WPF dừng khi ghi đè ảnh preview đã có.
**Bằng chứng:** lần kiểm V2-04 ngày 2026-12-11 báo `IOException: user-mapped section open` tại `File.Create` cho `layout-1366x768.png`.
**Nguyên nhân:** file ảnh đích đang có memory mapping; thao tác truncate trực tiếp bị Windows từ chối.
**Cách xử lý:** encode vào bộ nhớ, ghi file tạm cạnh đích rồi `File.Move(temporary, target, overwrite: true)`; không đóng tiến trình của chủ dự án.
**Phạm vi:** harness xuất PNG cục bộ trên Windows; nếu thao tác thay thế vẫn bị khóa thì báo lỗi, không coi ảnh cũ là kết quả mới.
## Tham chiếu

- Chỉ mục tài liệu (hiện hành / căn cứ / lịch sử): `docs/README.md`. Lộ trình: `docs/Lo-trinh-trien-khai.md`.
- Review: `docs/reviews/README.md` · Phiếu việc: `docs/tasks/README.md` · Quyết định: `docs/adr/`.
