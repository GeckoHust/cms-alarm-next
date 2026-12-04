# GD-05b — ARM / DISARM theo site: kho lưu, lệnh, nguồn cho giao diện — 2026-11-27

Trạng thái: Chờ kiểm tra — Claude làm 2026-11-27 trên nhánh `claude/focused-chatelet-cfc8f9`; commit `9643520`, gộp vào `main` `e3dc243` (2026-12-04)
Loại: Lõi + CSDL + lớp nối
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-quan-ly-site.md` mục 2.3, `docs/Ke-hoach-luat-canh-bao.md` mục 3.4, `Core/EventAlarm/Model/ArmStates.cs`,
mẫu kho luật (`Core/EventAlarm/Ports/RulePorts.cs`, `Infrastructure/EventAlarm/EfRuleStore.cs`, `Server/EventAlarm/{MemoryRuleStore,RuleCatalog,AlarmCatalogs}.cs`).

## Bối cảnh
Chủ dự án chốt làm luôn ARM / DISARM theo site (trước để G1-A5). Phiếu này làm phần dữ liệu và lệnh; giao diện dùng ở GD-05c / GD-05d.

## Yêu cầu / tiêu chí nghiệm thu
1. Core: port `IArmStateStore` và use case `ArmControlService`: đọc `ArmStates` (kèm revision từng nhóm); `SetAsync(ArmGroup, ArmState target,
   long expectedRevision, actor, ct)`. Chỉ nhận `Armed` / `Disarmed` (`Unknown` ⇒ từ chối); revision cũ ⇒ `ModifiedElsewhere`; site không còn ⇒ lỗi rõ;
   ghi nhật ký thao tác (ai, nhóm, từ → sang). Đặt cùng trạng thái hiện tại ⇒ không đổi revision, không ghi nhật ký thừa.
2. Chưa nạp / đọc lỗi ⇒ mọi nhóm `Unknown` — **không bao giờ coi là DISARM** (quy tắc chung "Unknown ≠ không").
3. Infrastructure: bảng `arm_states` (khoá nhóm site id hoặc "chưa có site"; `state`, `revision`, `changed_at timestamptz`, `changed_by`), migration Up/Down;
   xoá site ⇒ dòng ARM của site bị xoá theo (cùng giao dịch hoặc FK cascade).
4. Server: `--no-db` dùng kho bộ nhớ có dữ liệu mẫu (vài site ARM, vài DISARM, một site chưa rõ); có CSDL dùng EF store, nạp vào bộ đệm ở nền.
5. Server.Ui `Data`: `IArmControl` (`States`, `Version`, `SetAsync`) trong `UiServices`; đọc từ bộ đệm, không đọc CSDL trên luồng giao diện.
6. Luật phụ thuộc giữ nguyên (ArchitectureTests đạt).

## Được sửa — CHỈ các tệp này
- Mới: `Core/EventAlarm/Ports/ArmPorts.cs`, `Core/EventAlarm/UseCases/ArmControlService.cs`, `Infrastructure/EventAlarm/{ArmEntities,EfArmStateStore}.cs` + migration,
  `Server/EventAlarm/{MemoryArmStateStore,ArmControl}.cs`, `Server.Ui/Data/Arm.cs`
- Sửa: `Core/EventAlarm/Model/ArmStates.cs` (chỉ thêm, không đổi nghĩa), `Infrastructure` DbContext, `Server/EventAlarm/AlarmCatalogs.cs` (đăng ký),
  `Server.Ui/Data/UiServices.cs`, nơi dựng `UiServices`, `Server/Demo/*` (dữ liệu mẫu)
- Test: `tests/CmsAlarmNext.Core.Tests`, `tests/CmsAlarmNext.Infrastructure.Tests`, `tests/CmsAlarmNext.Server.Ui.Tests` (sửa nơi dựng `UiServices` nếu cần)
- `docs/Ke-hoach-quan-ly-site.md` (trạng thái); phiếu này.

## Không được
- Sửa trang giao diện (`Pages/*`, `Shell/*` — GD-05a / c / d); dựng `RuleContext` / nối luồng sự kiện (G1-A4); thêm gói; chạy INSERT/UPDATE/DELETE trên CSDL thật
  (chỉ CSDL thử của test); commit khi chưa yêu cầu; push.

## Bẫy liên quan
- Tài khoản Claude khác cùng máy: dùng CSDL thử riêng (CLAUDE.md gotcha 4).
- Migration idempotent, có Down. Thời gian `timestamptz` UTC.
- Tệp `.cs`/`.md` CRLF (Write tạo LF ⇒ đổi).

## Tự kiểm
- `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test CmsAlarmNext.sln` (kể cả ArchitectureTests).
- Test: ARM / DISARM, revision cũ, từ chối `Unknown`, đặt trùng trạng thái, đọc lỗi ⇒ Unknown, nhóm "chưa có site", xoá site xoá dòng ARM, nhật ký.

## Kết quả — người triển khai ghi
Code ở worktree `.claude/worktrees/focused-chatelet-cfc8f9` (nhánh `claude/focused-chatelet-cfc8f9`), **chưa commit**. Phiếu này là bản sao trong worktree (bản gốc chưa
được git theo dõi ở thư mục chính) — khi gộp nhánh, bản trong thư mục chính sẽ trùng tên.
- Tệp đã sửa:
  - Mới: `Core/EventAlarm/Ports/ArmPorts.cs` (`IArmStateStore`, `IArmSiteDirectory` — tra tên site, chưa nạp ⇒ Unknown),
    `Core/EventAlarm/UseCases/ArmControlService.cs`, `Infrastructure/EventAlarm/{ArmEntities,EfArmStateStore}.cs`,
    `Infrastructure/Migrations/20261127075859_ArmStates.cs` (+ `.Designer.cs`, snapshot; sinh bằng `dotnet ef migrations add ArmStates`),
    `Server/EventAlarm/{MemoryArmStateStore,ArmControl}.cs` (`ArmControl` + `DeviceArmSiteDirectory`), `Server/Demo/DemoArms.cs`, `Server.Ui/Data/Arm.cs`.
  - Sửa: `Core/EventAlarm/Model/ArmStates.cs` (chỉ thêm `ArmGroupState`, `ArmCatalogState`, `ArmIssue`, `ArmProblem`), `Infrastructure/Database/CmsDbContext.cs`,
    `Server/EventAlarm/AlarmCatalogs.cs` (`Arms`, nạp nền, `OnSiteDeletedAsync`), `Server/Demo/DemoEnvironment.cs`, `Server/Demo/DemoDeviceCatalog.cs`
    (hook `SiteDeleted` gọi sau khi xoá site thành công), `Server.Ui/Data/UiServices.cs` (thêm `IArmControl Arms`).
  - **Ngoài danh sách phiếu:** `Server/Program.cs` — thêm tham số `armStore: new EfArmStateStore(...)` (cùng điều kiện với luật) để chế độ CSDL dùng EF store (tiêu chí 4);
    nơi chọn store CSDL chỉ nằm ở đây.
  - Test: mới `Core.Tests/ArmControlServiceTests.cs` (13), `Infrastructure.Tests/ArmStoreTests.cs` (6 đơn vị + 6 tích hợp PostgreSQL), `Server.Ui.Tests/ArmControlTests.cs` (4);
    sửa `Infrastructure.Tests/CameraStoreTests.cs` (migration cuối = `_ArmStates`), `DatabaseTests.cs` (danh sách bảng + dòng Down/Up `_ArmStates`).
  - Không sửa `Pages/*`, `Shell/*`; không nối `RuleContext`; không thêm gói.
- Thiết kế đáng chú ý:
  - Bảng `arm_states`: khoá `group_id` = id site, hoặc `Guid.Empty` cho "Chưa có site"; `site_id` FK → `sites` **CASCADE** (xoá site xoá dòng ARM cùng giao dịch);
    CHECK `state IN ('armed','disarmed')` (không bao giờ lưu Unknown), `revision >= 1`, `group_id` / `site_id` khớp nhau (viết rõ `IS NOT NULL` vì CHECK ra NULL coi là đạt).
  - `ArmControlService.SetAsync`: quyền `arming.control` (fail-closed) → chỉ Armed / Disarmed (`InvalidTarget`) → chưa nạp ⇒ `SourceUnavailable` → site `Missing` ⇒
    `SiteNotFound` (site chưa rõ ⇒ để FK quyết định) → revision lệch ⇒ `ModifiedElsewhere` → đúng trạng thái ⇒ thành công, không ghi, không nhật ký → ghi + nhật ký
    (`site_armed` / `site_disarmed`, "Kho A: DISARM → ARM") cùng giao dịch. Trả `ArmProblem?` (null = thành công).
  - Chưa nạp, đọc lỗi, **hoặc ghi lỗi hạ tầng** (không biết đã lưu chưa) ⇒ mọi nhóm Unknown và yêu cầu nạp lại ở nền. Nhóm chưa có dòng = Unknown, revision 0.
  - `--no-db`: kho bộ nhớ mẫu — site xen kẽ ARM / DISARM, site cuối (theo tên) chưa rõ, "Chưa có site" ARM. `--legacy-db`: bộ nhớ trống (mọi site chưa rõ).
- Đã kiểm / kết quả:
  - `dotnet build CmsAlarmNext.sln`: 0 cảnh báo, 0 lỗi. `dotnet test CmsAlarmNext.sln`: 1596/1596 đạt (Core 530, Infrastructure 277, Server.Ui 648, DeviceGateway 63,
    MapView 78) — test tích hợp tự bỏ qua khi chưa đặt biến môi trường.
  - Tích hợp PostgreSQL thật trên CSDL thử `cmsnext_test_a` (`CMSNEXT_TEST_DBCONFIG=<thư mục chính>\.run\config\dbconfig.json`, `CMSNEXT_TEST_DATABASE=cmsnext_test_a`):
    `dotnet test tests\CmsAlarmNext.Infrastructure.Tests` 276/277 — mọi test ARM đạt (khứ hồi + nhật ký, hai bản cùng thêm / sửa ⇒ `ModifiedElsewhere`, xoá site xoá dòng
    ARM, site đã xoá ⇒ `SiteNotFound` qua FK, CHECK từ chối `unknown` / revision 0 / mất `site_id`), Down / Up mọi migration đạt.
    Test hỏng duy nhất `IdentityIntegrationTests.Migration_creates_identity_tables_and_can_go_down_and_up_again` là **lỗi có sẵn**: danh sách bảng mong đợi chỉ có 7 bảng
    tài khoản, đã sai từ khi có bảng thiết bị (DB-02) — không thuộc phiếu này, chưa sửa.
  - Không ghi trên CSDL `cmsnext` / `monitoringdb`; chưa cập nhật lược đồ `cmsnext` (Server chạy `--db` sẽ cần áp migration `ArmStates`).
- Chưa kiểm / lý do:
  - Repo hiện không có project `tests/CmsAlarmNext.ArchitectureTests` (và không có `build.ps1`) sau khi dựng lại repo — đã tự rà: tệp Core chỉ dùng `Core.*`; `Model/` không
    dùng `Ports` / `UseCases`; `Server.Ui/Data/Arm.cs` chỉ dùng model Core như `Rules.cs`.
  - `EfDeviceStoreIntegrationTests` (Server.Ui, xoá site qua danh mục thiết bị CSDL) chưa chạy; phần cascade đã kiểm ở Infrastructure.
  - ARM chưa tác động luật (G1-A4 dựng `RuleContext`); chưa có giao diện (GD-05c / d). Chưa cập nhật trạng thái trong `Ke-hoach-quan-ly-site.md` (tệp chưa được git theo dõi,
    chỉ có ở thư mục chính).
- Giới hạn đã biết: bản nhớ cũ (hai tiến trình Server cùng một CSDL) bấm lại đúng trạng thái nó đang nhớ ⇒ coi là đã đúng, không ghi (một Server một CSDL thì không gặp).
- Ghi chú: lúc thử đã lỡ in chuỗi mật khẩu **đã mã hoá DPAPI máy** của `.run\config\dbconfig.json` vào log phiên (không phải mật khẩu rõ, chỉ giải được trên máy này).

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
