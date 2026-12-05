# HT-01 — Trang Hệ thống: lõi cấu hình, khung 4 tab, tab Đơn vị sử dụng — 2026-12-05

Trạng thái: Sẵn sàng giao Codex (kế hoạch `docs/Ke-hoach-he-thong.md` đã duyệt 2026-12-05)
Loại: Tính năng + Giao diện
Người triển khai: Codex
Người kiểm tra: Claude

## Đọc trước
`AGENTS.md`, `CLAUDE.md` (Gotchas 1, 5, 6; Quy tắc phụ thuộc; Quy ước), `docs/Ke-hoach-he-thong.md` (mục 3, 4, 5.1, 7, 10 — **nguồn chính**),
`docs/tasks/README.md`. Mã mẫu để bám (chỉ đọc):
- Lõi danh mục: `Core/Common/CatalogService.cs`, `Core/Notification/UseCases/ContactCatalogService.cs` (+ test `tests/CmsAlarmNext.Core.Tests/ContactCatalogServiceTests.cs`, `CatalogFakes.cs`).
- Kho CSDL + nhật ký cùng giao dịch: `Infrastructure/Notification/EfContactStore.cs`, `Infrastructure/Audit/AuditLogRows.cs` (`AddConsoleAudit`);
  đọc / ghi `system_info` có điều kiện: `Server/Devices/EfDeviceStore.cs` (khoá `LocalSiteKey`).
- Nạp nền + thử lại: `Server/EventAlarm/CatalogLoader.cs`, `Server/EventAlarm/AlarmCatalogs.cs`; lớp nối giao diện: `Server/Notification/ContactCatalog.cs`.
- Trang khoá theo quyền + tab: `Server.Ui/Pages/UsersPage.cs` (khoá xem, `Session_Changed`, `ApplyAccess`), `Server.Ui/Pages/NotificationsPage.cs` (`TabHeader`, chữ "sẽ làm").
- Form: `FormGrid` trong `Server.Ui/Controls/UiControls.cs`; test giao diện: `tests/CmsAlarmNext.Server.Ui.Tests/UsersPageTests.cs`.

## Bối cảnh
Trang Hệ thống còn `PlannedPage`. Phiếu này dựng **nền dùng chung cho cả module** (lõi cấu hình lưu `system_info`, kho CSDL / bộ nhớ, lớp nối, trang 4 tab có khoá xem)
và làm xong **tab Đơn vị sử dụng**. Tab Bảo mật (HT-02), Cơ sở dữ liệu (HT-03), Dọn dữ liệu (HT-04) đợt này chỉ hiện chữ "sẽ làm".
**Không cần migration** — bảng `system_info` đã có (`key` ≤ 100, `value` ≤ 4000, `updated_at timestamptz`).

## Yêu cầu / tiêu chí nghiệm thu

### Lõi — `src/Server/CmsAlarmNext.Core/Settings/` (namespace `CmsAlarmNext.Core.Settings.*`; KHÔNG đặt `…Core.System`)
1. `Model/SystemSettings.cs`:
   - `OrganizationProfile(string Name, string Address, string Phone, string Email)` + `Empty` (bốn chuỗi rỗng).
   - `Versioned<T>(T Value, long Revision)` — `Revision = 0`: chưa lưu lần nào (đang dùng mặc định).
   - `SystemSettingsState(Versioned<OrganizationProfile> Organization)` + `Empty`. Thiết kế để HT-02 / HT-03 thêm `Security`, `Backup` mà không đổi chỗ khác nhiều.
   - `SystemSettingsChanges` — nhóm nào đổi thì mang (giá trị mới, revision mong đợi, revision mới); dùng cho `ICatalogStore.SaveAsync`.
   - `SystemSettingsIssue` (`PermissionDenied`, `SourceUnavailable`, `Conflict`, `OrganizationNameRequired`, `OrganizationNameTooLong`, `AddressTooLong`,
     `PhoneTooLong`, `PhoneInvalid`, `EmailTooLong`, `EmailInvalid`) + `SystemSettingsProblem(SystemSettingsIssue Issue)`.
   - `SettingsAuditActions.OrganizationUpdated = "settings_organization_updated"` (mã ổn định, lưu CSDL).
2. `Model/OrganizationRules.cs` (hàm thuần): `Normalize` bỏ khoảng trắng đầu / cuối mọi trường; `Validate` theo bảng mục 5.1 kế hoạch
   (Tên 1–200 bắt buộc; Địa chỉ ≤ 300; Điện thoại ≤ 30, chỉ chữ số, khoảng trắng, `+ - . ( )`; Email ≤ 100, trống hoặc một `@`, có `.` sau `@`, không khoảng trắng).
   Hằng số độ dài `public const` để giao diện đặt `MaxLength`.
3. `Ports/ISystemSettingsStore.cs`: `ISystemSettingsStore : ICatalogStore<SystemSettingsState, SystemSettingsChanges, SystemSettingsProblem>`.
4. `UseCases/SystemSettingsService.cs`: kế thừa `CatalogService<…>`, quyền `Permissions.SystemManage`, tên "cấu hình hệ thống".
   `SaveOrganizationAsync(long expectedRevision, OrganizationProfile draft, CatalogActor actor, CancellationToken)`:
   chuẩn hoá → kiểm luật (lỗi ⇒ trả **mọi** lỗi, không lưu) → revision khác bản trong bộ nhớ ⇒ `Conflict` → không đổi gì ⇒ thành công, không gọi kho →
   lưu với `Revision + 1` kèm nhật ký `settings_organization_updated`, chữ "Sửa thông tin đơn vị sử dụng", chi tiết = **tên đơn vị** (không ghi điện thoại / email).

### Hạ tầng — `src/Server/CmsAlarmNext.Infrastructure/Settings/EfSystemSettingsStore.cs`
5. Khoá `settings.organization`, giá trị JSON có `revision`. DTO JSON: lớp `public`, **không lồng**, `[JsonPropertyName]` tường minh.
6. `LoadAsync`: không có dòng ⇒ `Empty` revision 0; JSON hỏng ⇒ `Empty` revision 0 **và** báo qua tham số `Action<string, Exception>? warning` (không ném).
7. `SaveAsync` trong **một giao dịch**: `SELECT … FOR UPDATE` dòng của khoá → revision đang lưu (dòng hỏng = 0) khác revision mong đợi ⇒ trả `Conflict`;
   có dòng ⇒ cập nhật `value`, `updated_at`; chưa có ⇒ `INSERT … ON CONFLICT (key) DO NOTHING`, 0 dòng ⇒ `Conflict`; cùng giao dịch `db.AddConsoleAudit(...)`.
   SQL tham số hoá (`FormattableString` / LINQ), không nối chuỗi. Lỗi hạ tầng ném ra (lõi xử lý "không biết đã lưu chưa").
   Kiểm độ dài JSON ≤ 4000 trước khi ghi (luật lõi đã giới hạn; vượt ⇒ ném `InvalidOperationException`, không cắt).

### Server — `src/Server/CmsAlarmNext.Server/Settings/`
8. `MemorySystemSettingsStore.cs`: kho bộ nhớ cho bản mẫu (cùng ngữ nghĩa revision / `Conflict`).
9. `SystemSettingsCatalog.cs`: cài `ISystemSettingsCatalog` (mục 11) trên `SystemSettingsService`; nạp nền bằng `CatalogLoader` (`Start()`, `DisposeAsync`);
   ghi chạy trên thread pool, **không tự báo lỗi** (giao diện báo một lần); nhật ký: gọi `audited` của service → `DemoAuditFeed.Record(...)` như các danh mục khác.
10. `Demo/DemoEnvironment.cs`: tham số mới `ISystemSettingsStore? settingsStore = null` (null ⇒ `MemorySystemSettingsStore`), thuộc tính `internal SystemSettingsCatalog SystemSettings`,
    đưa vào `UiServices`, dừng trong `Dispose()` (chờ ≤ 5 s như các danh mục khác).
    `Program.cs`: `settingsStore: databaseOptions is null ? null : new EfSystemSettingsStore(databaseOptions, …)`, gọi `demo.SystemSettings.Start()` cùng chỗ các `Start()` khác.
    `Demo/README.md`: một dòng về kho cấu hình hệ thống trong bộ nhớ.

### Giao diện — `src/Server/CmsAlarmNext.Server.Ui/`
11. `Data/SystemSettings.cs`: `ISystemSettingsCatalog` — `IsLoaded`, `Version`, `SystemSettingsState State`, `Task RefreshAsync()`,
    `Task<CatalogWriteResult<SystemSettingsProblem>> SaveOrganizationAsync(long expectedRevision, OrganizationProfile profile, AdminUser actor, CancellationToken)`.
    `Data/UiServices.cs`: thêm `ISystemSettingsCatalog Settings` (đặt ngay sau `Users`).
12. `Security/UiOperation.cs`: `SystemSettings` ("Op_SystemSettings", `Permissions.SystemManage`), thêm vào `All`.
13. `Shell/PageCatalog.cs`: dòng `System` ⇒ `c => new SystemPage(c)` (giữ key, chữ, icon, nhóm).
14. `Pages/SystemPage.cs`: 4 tab `TabHeader` — **Đơn vị sử dụng** · **Bảo mật** · **Cơ sở dữ liệu** · **Dọn dữ liệu**; ba tab sau hiện chữ "sẽ làm"
    (`System_SecurityPlanned` "Tự đăng xuất, khoá đăng nhập — HT-02", `System_DatabasePlanned` "Kết nối, sao lưu — HT-03",
    `System_CleanupPlanned` "Dọn dữ liệu theo hạn và dung lượng ổ — sau luồng sự kiện"). **Khoá xem** như `UsersPage`: chưa đăng nhập ⇒ `System_Locked` + nút đăng nhập;
    đăng nhập thiếu `system.manage` ⇒ `System_Denied {0}`; khi khoá **không hiện dữ liệu** (ô trống). Hẹn giờ 1 s gọi `Poll()` theo `Version`.
15. `Pages/SystemOrganizationPanel.cs` (form `FormGrid` trên trang, không phải hộp thoại):
    - Mục "Thông tin đơn vị": Tên đơn vị * (rộng), Địa chỉ (rộng), Điện thoại + Email (cùng hàng). `MaxLength` theo hằng số lõi. Dòng gợi ý dưới form:
      "Dùng cho tiêu đề báo cáo, thông báo và gói hỗ trợ ở các phần sau." Chưa có tên ⇒ dòng nhắc "Chưa nhập tên đơn vị".
    - Nút **Lưu** (chỉ bật khi đã đổi và không đang lưu) / **Hoàn tác** (về giá trị đã lưu). Lưu: `Gate.Require(owner, UiOperation.SystemSettings)` → người thao tác →
      gọi catalog ngoài luồng giao diện; lỗi lõi hiện **mỗi lỗi một dòng** dưới form (chữ `SystemProblem_<Issue>`); `Conflict` ⇒ báo "đã đổi ở nơi khác" và nạp giá trị mới;
      lỗi hạ tầng ⇒ báo một lần qua `Errors.Report` + dòng "Không lưu được"; thành công ⇒ dòng "Đã lưu lúc HH:mm".
    - `Version` đổi: chưa sửa ⇒ nạp giá trị mới vào ô; đang sửa ⇒ giữ ô.
    - Móc test như `UserEditorDialog` (`Fill`, `ProblemText`, …) — `internal`.
16. `Localization/SystemFormat.cs`: chữ lỗi (`ProblemLines`), thời điểm lưu.
17. `Resources/Strings.resx` + `Strings.en-US.resx`: mọi khoá mới đủ VI + EN (`Op_SystemSettings`, `System_*`, `SystemProblem_*`, `Org_*`…);
    **xoá khoá `Planned_System`** (không còn dùng — kiểm bằng grep).

### Kiểm thử (mới)
18. `tests/CmsAlarmNext.Core.Tests/SystemSettingsServiceTests.cs`: luật (từng biên dưới / trên, ký tự điện thoại, email trống / sai, chuẩn hoá);
    service: thiếu quyền ⇒ `PermissionDenied` và **kho không được gọi**; chưa nạp ⇒ `SourceUnavailable`; revision cũ ⇒ `Conflict`; không đổi ⇒ thành công, kho không được gọi;
    lưu ⇒ revision + 1, `Version` tăng, nhật ký đúng mã, chi tiết **không chứa** điện thoại / email; kho ném ⇒ ném ra, lần ghi sau đọc lại trước.
19. `tests/CmsAlarmNext.Infrastructure.Tests/SystemSettingsStoreTests.cs`: tích hợp PostgreSQL theo khuôn `ArmStoreTests.cs` (**tự bỏ qua** khi không có `CMSNEXT_TEST_DB`):
    không có dòng; lưu ⇒ đọc lại đúng + có dòng `audit_log`; hai lần lưu cùng revision mong đợi ⇒ lần 2 `Conflict`; JSON hỏng ⇒ mặc định + lưu đè được; tiếng Việt giữ nguyên.
20. `tests/CmsAlarmNext.Server.Ui.Tests/SystemPageTests.cs` (STA, `DemoEnvironment.Create(preferencesPath, startBackgroundLog: false)`):
    chưa đăng nhập ⇒ khoá, ô trống; người không có `system.manage` ⇒ `System_Denied`; quản trị mẫu (`DemoIdentity.DemoLogin`) sửa + Lưu ⇒ catalog có giá trị mới,
    nhật ký thao tác có dòng; nhập sai ⇒ đủ các dòng lỗi; Hoàn tác; dữ liệu đổi nơi khác khi không sửa ⇒ ô cập nhật; ba tab còn lại hiện chữ "sẽ làm".
    Ảnh harness (`CMS_UI_PREVIEW_DIR`, `DrawToBitmap` trên `PreviewMainForm`): `ht01-system-{vi,en}-{1024,1280}.png` — chữ không bị cắt.

## Được sửa — CHỈ các tệp này
- Mới: `src/Server/CmsAlarmNext.Core/Settings/Model/SystemSettings.cs`, `…/Settings/Model/OrganizationRules.cs`, `…/Settings/Ports/ISystemSettingsStore.cs`,
  `…/Settings/UseCases/SystemSettingsService.cs`; `src/Server/CmsAlarmNext.Infrastructure/Settings/EfSystemSettingsStore.cs`;
  `src/Server/CmsAlarmNext.Server/Settings/MemorySystemSettingsStore.cs`, `…/Settings/SystemSettingsCatalog.cs`;
  `src/Server/CmsAlarmNext.Server.Ui/Data/SystemSettings.cs`, `…/Pages/SystemPage.cs`, `…/Pages/SystemOrganizationPanel.cs`, `…/Localization/SystemFormat.cs`;
  ba tệp test ở mục 18–20.
- Sửa: `src/Server/CmsAlarmNext.Server/Demo/DemoEnvironment.cs`, `…/Demo/README.md`, `…/Program.cs`;
  `src/Server/CmsAlarmNext.Server.Ui/Data/UiServices.cs`, `…/Security/UiOperation.cs`, `…/Shell/PageCatalog.cs`,
  `…/Resources/Strings.resx`, `…/Resources/Strings.en-US.resx`.
- `docs/tasks/HT-01-khung-trang-he-thong.md` — chỉ ghi Trạng thái và Kết quả.
- Cần sửa tệp khác (vd test cũ đếm số `UiOperation`, đếm trang `PlannedPage`) ⇒ **ghi vào Kết quả lý do**; tệp ngoài `tests/` thì dừng và hỏi.

## Không được
- Sửa ngoài danh sách; đổi `AuthenticationService`, `AdminSession`, `InactivityMonitor` (HT-02); thêm migration, gói NuGet, đổi API / lược đồ khác.
- Chạy Server / app thật; chạy test tích hợp PostgreSQL (cần chủ dự án cho phép — để chủ dự án / Claude chạy); dừng tiến trình `CmsAlarmNext.Server` đang chạy.
- Đọc / in `dbconfig.json`, pgpass, `PGPASSWORD`, chuỗi kết nối thật, `.run/`; chụp cả màn hình.
- Sửa / hoàn tác `src/Server/CmsAlarmNext.Server/Properties/launchSettings.json` (chủ dự án đang sửa); sửa `tiendotrienkhai.md` (Claude cập nhật).
- Commit, push, đổi nhánh.

## Bẫy liên quan
- **Gotcha 5**: bin Debug / Release bị khoá ⇒ mọi lệnh build / test thêm `--artifacts-path <thư mục tạm riêng của Codex>`.
- **Gotcha 6 / Quy ước**: `.cs`, `.md`, `.resx` là **CRLF**; resx UTF-8 **có BOM**. Tệp mới viết xong kiểm bằng `file`.
- `TreatWarningsAsErrors` + `AnalysisLevel 10.0`: 0 cảnh báo. Thuộc tính kiểu delegate trên control cần `[Browsable(false)]` +
  `[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]` (WFO1000).
- Core thuần: không EF Core / Npgsql / WinForms trong `Core/Settings`.
- DTO JSON public, không lồng (quy tắc obfuscation). `system_info.value` ≤ 4000.
- `Versioned.Revision` là lá chắn ghi đè: Lưu phải gửi revision lúc **nạp vào form**, không phải revision mới nhất lúc bấm.
- Test giao diện: STA (`Sta.Run`), chờ task bằng vòng `Application.DoEvents()` như `UsersPageTests`; ảnh: đặt ngôn ngữ **sau** `form.Show()`.
- Ghi lỗi hạ tầng = "không biết đã lưu chưa": không báo "đã lưu", không báo "chưa lưu" chắc chắn — báo "Không lưu được, đã đọc lại".

## Tự kiểm
- `dotnet build CmsAlarmNext.sln --artifacts-path <tmp>` — 0 cảnh báo, 0 lỗi.
- `dotnet test CmsAlarmNext.sln --artifacts-path <tmp>` — đạt hết (test tích hợp PostgreSQL tự bỏ qua); ghi số test từng project.
- Ảnh `ht01-system-{vi,en}-{1024,1280}.png` trong thư mục tạm — xem lại: không cắt chữ, tab "sẽ làm" đúng chữ, form khoá không lộ dữ liệu.
- `git status` + `git diff --stat`: chỉ các tệp trong "Được sửa"; `file` các tệp mới: CRLF.

## Kết quả — người triển khai ghi
- Tệp đã sửa:
- Đã kiểm / kết quả:
- Chưa kiểm / lý do:

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
