# LCB-03 — Lưu luật cảnh báo và danh bạ vào CSDL; xoá kênh xoá luật của kênh — 2026-11-24

Trạng thái: Chờ kiểm tra (chủ dự án giao 2026-11-24; Claude làm xong cùng ngày, chưa commit)
Loại: CSDL + nối dịch vụ
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-luat-canh-bao.md` mục 3.1, 3.6, 4, 5; phiếu LCB-01 (Kết quả); mẫu: `EfCameraStore`, `CameraEntities`, `EfDeviceStore`, `DemoDeviceCatalog`.

## Bối cảnh
LCB-01 / 02 chỉ có lõi. Phiếu này thêm bảng, nơi lưu, adapter sang thiết bị / camera / danh bạ và nối vào danh mục thiết bị để xoá kênh kéo theo luật. Chưa có trang giao diện (LCB-04, 05).

## Yêu cầu / tiêu chí nghiệm thu
1. Migration `AlarmRules` (Up + Down): `contacts`, `alarm_rules`, `alarm_rule_outputs`, `alarm_rule_cameras`, `alarm_rule_recipients`; unique tên luật không phân biệt hoa / thường; CHECK theo kế hoạch 3.6.
   Model và migration khớp nhau (test có sẵn).
2. `EfRuleStore`, `EfContactStore`: nguyên khối kèm `audit_log`; sửa / xoá chỉ khi `revision` còn khớp; bảng con thay nguyên khối; vi phạm ràng buộc đổi sang lỗi nghiệp vụ đúng trường; mã điều kiện lạ ⇒ báo lỗi, không đoán.
3. Xoá kênh DI ⇒ luật của kênh mất; xoá kênh DO ⇒ output đó mất khỏi luật (khoá ngoại CASCADE; nơi lưu trong bộ nhớ làm giống hệt). Nhật ký ghi từng luật bị xoá / bị gỡ output **trong cùng giao dịch** với xoá kênh.
   Xoá xong danh mục luật đọc lại. Danh mục luật **chưa nạp** ⇒ không cho xoá kênh (không biết mất luật nào), thiết bị vẫn xoá mềm được.
4. Hộp xoá thiết bị / kênh hiện đúng số luật; chưa biết ⇒ "?" chứ không phải 0.
5. Sửa luật vừa bị xoá theo kênh ⇒ báo lỗi, không tạo lại (CSDL và bộ nhớ).
6. Thiết bị, camera, người nhận xoá mềm: luật giữ nguyên.
7. Có CSDL: nạp ở nền, lỗi thì báo một lần và thử lại giãn dần; `--no-db` / `--legacy-db`: nơi lưu trong bộ nhớ, nạp xong ngay. Không ghi số điện thoại, email, Zalo ID vào nhật ký.

## Được sửa — CHỈ các tệp này
- Mới: `Infrastructure/EventAlarm/*`, `Infrastructure/Notification/*`, `Infrastructure/Audit/AuditLogRows.cs`, `Infrastructure/Migrations/*_AlarmRules*.cs`; `Server/EventAlarm/*`, `Server/Notification/*`, `Server/Devices/IDeviceRuleUsage.cs`
- Sửa: `Infrastructure/Database/CmsDbContext.cs`, `Infrastructure/Migrations/CmsDbContextModelSnapshot.cs`; `Core/Common/CatalogService.cs` (chỉ: đọc lại lỗi ⇒ lần ghi sau đọc lại trước);
  `Server/Demo/{DemoDeviceCatalog, DemoEnvironment}.cs`, `Server/Demo/README.md`, `Server/Program.cs` (chỉ truyền nơi lưu và khởi động nạp); `Server.Ui/Data/Devices.cs` (hai bản ghi ảnh hưởng), `Server.Ui/Pages/DeviceDialogs.cs` (hai dòng hiện số luật)
- Test: `Infrastructure.Tests/{RuleStoreTests (mới), DatabaseTests, CameraStoreTests}.cs`, `Server.Ui.Tests/{AlarmCatalogsTests (mới), EfDeviceStoreIntegrationTests}.cs`, `Core.Tests/RuleCatalogServiceTests.cs`
- `docs/Ke-hoach-luat-canh-bao.md` — chỉ dòng trạng thái; phiếu này — Kết quả và trạng thái.

## Không được
- Sửa ngoài danh sách (cần thì ghi vào phiếu, báo chủ dự án), kể cả 6 tệp CAM-05 đang chờ commit (**không** thêm chữ vào `Strings*.resx`, không sửa `CamerasPage.cs` — số luật khi xoá camera để LCB-05);
  thêm gói NuGet; chạy test PostgreSQL khi chưa được phép; cập nhật lược đồ CSDL dev; commit khi chưa yêu cầu; push.

## Bẫy liên quan
- Vai trò không đọc bảng của vai trò khác: Directory hỏi luật qua `IDeviceRuleUsage`, Notification qua `IContactUsage`. Khoá ngoại qua vai trò thì được (như `cameras` → `sites`).
- Hàm hỏi luật gọi **trong khoá** của danh mục thiết bị: chỉ đọc ảnh chụp, không lấy khoá, không gọi ngược. Đọc lại danh mục luật chạy **sau** khi nhả khoá ghi thiết bị.
- Nhật ký cắt ở 1000 ký tự ⇒ mỗi luật một dòng, không gom vào dòng "Xoá kênh".
- Xoá kênh không tăng `revision` của luật: bản nhớ cũ ghi lại output đã mất phải bị khoá ngoại chặn ⇒ bảng con luôn ghi lại, không bỏ qua khi "không đổi".
- EF `HasPendingModelChanges`, Down theo thứ tự ngược. Tệp sinh bởi `dotnet ef` có BOM, kiểu xuống dòng theo tệp có sẵn.
- Build `--artifacts-path` thư mục tạm (bản đang chạy khoá `bin`); sinh migration trên bản chép.

## Tự kiểm
- `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test CmsAlarmNext.sln`.
- Phá thử điều kiện chính, test phải đỏ.
- PostgreSQL (`cmsnext_test_a` bị xoá sạch): **hỏi trước khi chạy** — CASCADE khi xoá kênh, Down / Up, hai nơi sửa cùng luật, CHECK.

## Kết quả — người triển khai ghi
- Commit: chưa (chủ dự án chưa yêu cầu), nhánh `main`.
- Tệp đã sửa: đúng danh sách trên, không đụng 6 tệp CAM-05. Migration `20261124144731_AlarmRules` sinh bằng `dotnet ef` trên bản chép; snapshot chỉ thêm dòng.
- Quyết định nhỏ khi làm:
  - Danh mục luật **chưa nạp** ⇒ không cho xoá kênh. Hệ quả: CSDL chưa "Cập nhật lược đồ" thì trang Thiết bị không xoá được kênh cho tới khi cập nhật (thêm / sửa / xoá thiết bị vẫn chạy). Chữ báo dùng lại
    `DevIssue_SourceUnavailable` ("chưa đọc được danh mục thiết bị…") vì phiếu không sửa resx — LCB-05 thêm chữ riêng.
  - Nhật ký mỗi luật một dòng (`rule_deleted_with_channel`, `rule_output_removed`), cùng giao dịch với xoá kênh.
  - Bảng con của luật luôn ghi lại khi sửa, kể cả không đổi: bản nhớ cũ còn giữ output đã mất theo kênh thì khoá ngoại chặn.
  - Đọc bốn bảng luật trên một ảnh chụp (`RepeatableRead`).
  - Bộ nạp nền viết riêng (`CatalogLoader`); hai vòng nạp cũ (thiết bị, camera) không sửa.
  - Không có luật mẫu ở phiếu này (chưa có trang để xem) — LCB-05.
- Đã kiểm / kết quả:
  - Build cả solution 0 cảnh báo; `dotnet test` xanh (Core 373, Infrastructure 197, Server.Ui 410 tại phiếu này).
  - **PostgreSQL** (chủ dự án cho phép, chỉ `cmsnext_test_a`): Infrastructure 196/197, `EfDeviceStoreIntegrationTests` 6/6. Test đỏ duy nhất `IdentityIntegrationTests.Migration_creates_identity_tables…`
    **đỏ sẵn ở HEAD `97b9631`** (danh sách 7 bảng viết cứng từ trước DB-02) — ngoài phạm vi, không sửa, xem "Ghi nhận".
  - Phá thử ngoài repo: 60 chỗ không cần CSDL (57 đỏ ngay, 2 lọt vì thiếu ca test — đã bổ sung, 1 là điều kiện thừa — đã bỏ); 36 chỗ trên PostgreSQL (25 đỏ ngay, 11 lọt vì ca test chưa đổi đủ trường — đã bổ sung,
    chạy lại cả 11 đỏ).
- Chưa kiểm / lý do: CSDL dev `cmsnext` chưa cập nhật lược đồ (việc của chủ dự án); chưa chạy app thật; nhánh "đổi mã hiệu làm mất kênh" chưa tới được (chỉ có một mã hiệu). Codex chưa review.
- Ghi nhận:
  - Luật tạo đúng lúc kênh đang bị xoá (giữa lúc hỏi luật và lúc commit) vẫn mất theo kênh nhưng không có dòng nhật ký; hai giao dịch ngược chiều có thể deadlock, PostgreSQL huỷ một bên, bấm lại là được. Hiếm, không sửa.
  - Đề nghị phiếu nhỏ: sửa kỳ vọng của test `Migration_creates_identity_tables…` (một dòng).
  - LCB-05: chữ hộp xoá kênh nói rõ "luật sẽ bị xoá"; chữ riêng khi chưa biết luật; số luật khi xoá camera.

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
