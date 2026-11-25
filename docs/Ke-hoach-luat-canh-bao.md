# Kế hoạch — Module Luật cảnh báo (cấu hình + bộ luật + Thử luật + Danh bạ)

> Ngày: 2026-11-24 · Người lập: Claude · Trạng thái: **chủ dự án duyệt bản 2 ngày 2026-11-24** (mục 6 theo đề xuất). LCB-01…LCB-04 xong, chờ kiểm tra (mã commit ở từng phiếu); LCB-05 làm xong 2026-11-25, chờ chủ dự án F5, chưa commit. Chưa có Codex review.
> Bản 2: chủ dự án đổi sang **giữ logic phần mềm cũ, mỗi đầu vào lập luật riêng**; đã xử lý tự review S1.1–S1.11 (mục 8).
> Phiếu dự kiến: `tasks/LCB-01…06` (viết sau khi duyệt). Căn cứ: `Kich-ban-nghiep-vu-ban-cu.md` (KB-…, L-…), `Ke-hoach-giao-dien-server.md` mục 4.2, CMS cũ `cms_alarm_x64`.

## 1. Bối cảnh

Trang Luật báo động đang là trang khung (`PageCatalog.Rules` → `PlannedPage` GD-04). Chưa có bảng luật, Device Gateway, sự kiện, ARM thật, kênh gửi tin.
Sau đợt này: đặt luật cho từng đầu vào, lưu CSDL; có bộ quyết định thuần (không phụ thuộc hạ tầng) đã test theo kịch bản CMS cũ; thử được luật trên giao diện,
**không gửi gì, không điều khiển gì**. Khi có Device Gateway (G1-I1) thì nối tín hiệu vào bộ quyết định, không viết lại.

**Chủ dự án chốt 2026-11-24**

| # | Chốt | Hệ quả |
|---|---|---|
| 1 | Phạm vi: **cấu hình + bộ luật + Thử luật** | Làm trước một phần G1-A3; không thực hiện hành động thật |
| 2 | **Giữ logic phần mềm cũ: mỗi đầu vào lập luật riêng** (thay phương án luật nhiều đầu vào) | Một luật đúng **một** DI; một DI có thể có nhiều luật như CMS cũ (KB-27). Có lệnh **Sao chép sang đầu vào khác** |
| 3 | ARM theo **Site**; mỗi luật chọn **Khi ARM** hoặc **Luôn báo** (24 giờ) | Không chờ Khu vực / Vùng (GD-03). Khác CMS cũ (một cờ ARM toàn hệ thống) theo lựa chọn của chủ dự án |
| 4 | Người nhận lấy từ **Danh bạ**, làm luôn đợt này | Thêm vai trò Notification (phần danh bạ). SMTP, modem, Zalo OA để sau |

Nguyên tắc: chỗ nào không chốt khác thì **làm như CMS cũ**; chỉ bỏ lỗi đã biết của bản cũ (mục 2).

**Không làm đợt này:** đọc thiết bị, ghi sự kiện, vụ báo động, ARM / DISARM thật, lịch ARM, gửi tin, phát âm thanh, bật output, hình / PTZ, bản đồ — chỉ lưu cấu hình và tính quyết định.
Tab **Còi, đèn** (tự tắt sau N giây theo khung giờ từng thứ, KB-45) làm cùng G1-A5. Mã Contact ID, loại vùng, trễ vào / ra, nhóm người nhận, Excel luật, Migrator: để sau.
Bỏ hẳn như đã chốt: thẻ, điều khiển đèn, BDTT, MQTT ngoài; ô "Chọn thư mục ảnh" của từng luật (chủ dự án chốt 2026-11-25 — nơi lưu ảnh / clip do Server quyết, G1-A5).

## 2. Điều kiểm được ở CMS cũ

| Điểm | Bằng chứng | Bản mới |
|---|---|---|
| Luật gắn đúng một đầu vào; một đầu vào thêm được nhiều luật | `thêmCảnhBáo…_Click` không kiểm; `GetAlarm` trả danh sách (`MainForm:1211`) | Giữ |
| Nhiều luật cùng đầu vào: chạy hành động **từng luật**, ưu tiên cao trước | `MainForm:898-1072` | Giữ |
| Rearm tính theo luật, 1–100 giây, mặc định 5; trong thời gian đó luật **bị bỏ qua** | `AlarmProperty.Designer.cs`, `MainForm:1222-1251` | Giữ (một luật một đầu vào nên không che đầu vào khác) |
| Ưu tiên **5 mức 0–4** (KB-27 ghi 0–3) | `AlarmProperty.resx` `cbxAlarmPriority.Items…Items4` | Giữ 0–4; sửa KB-27 |
| Khung giờ hiệu lực: **một** khung mỗi ngày, qua nửa đêm được, mặc định 00:00:00–23:59:59 | `MainForm:1228-1253`, `AlarmProperty.Designer.cs` | Giữ; "Cả ngày" là lựa chọn riêng |
| Lịch rỗng / bắt đầu = kết thúc ⇒ im lặng vĩnh viễn (L-06) | `AlarmProperty.cs:174-192` | **Sửa:** không lưu được; mặc định Cả ngày |
| Hỏi luật làm mất lượt rearm (L-02, L-08) | `GetAlarm` ghi `lastTimeAlarm` (`MainForm:1251`) | **Sửa:** bộ quyết định thuần, hỏi không đổi trạng thái |
| `OutputActiveTime` **không có tác dụng** lúc chạy, giống `KeepOutputState` | Chỉ đọc / ghi ở `Configuration.cs:4195, 4225, 4280` | Giữ hai ô trên form; có tác dụng thật từ G1-A5 (mục 6 L6) |
| Camera: tích "Chụp ảnh" là **mở cửa sổ camera + chụp ảnh + ghi clip**; "tối đa 4" chỉ là chữ, không kiểm | `CreateAlarmTakeSnapShot` (`MainForm:1516`, `DisplayCamerasNew:1694`) | Giữ ý nghĩa; **chặn** quá 4 |
| Sao chép: cùng thiết bị, chỉ sang DI chưa có luật, tên `AL_<tên DI>` **không kiểm trùng**; sửa / xoá lại tìm luật **theo tên** ⇒ trùng tên thì sửa / xoá nhầm luật | `frmCopyAlarmTo.cs`, `AlarmProperty.btnCoppyTo_Click`, `AddAlarm`, `GetAlarmByName` | **Sửa:** theo id, tên duy nhất; sao chép được sang thiết bị khác (L-14 mới) |
| Xoá thiết bị ⇒ xoá luật của nó; xoá **một** đầu vào thì luật còn lại mồ côi | `DeleteIO(Device)` `Configuration.cs:2699`, `DeleteIO(InputOutput)` `:2677` | **Sửa:** xoá kênh xoá luôn luật của kênh (L-15 mới) |
| NO / NC: 1 = đóng, 0 = mở; bất thường khi khác `NormalState` ⇒ 0 = NO, 1 = NC | Chú thích `MainForm:696`, so sánh `:713` | Khớp `LegacyDeviceMapper` (theo mã nguồn; **chưa kiểm trên thiết bị**) |

## 3. Thiết kế

### 3.1 Phân lớp (như module Camera)

| Nơi | Nội dung |
|---|---|
| `Core/EventAlarm/Model` | `AlarmRule`, `InputRef` / `OutputRef` (thiết bị + số kênh), `ActiveTime`, `RuleRules` (kiểm hợp lệ), `RuleWarnings` ("Cần xem lại"), **`RuleEngine`** |
| `Core/EventAlarm/Ports`, `UseCases` | `IRuleStore`, `IPointDirectory` (kênh, thiết bị, site), `ICameraDirectory`, `IContactDirectory`; `RuleCatalogService` (kiểm lại `rules.manage`) |
| `Core/Notification/…` | `Contact`, `ContactRules`, `IContactStore`, `ContactCatalogService` (kiểm lại `notifications.manage`) |
| `Infrastructure/EventAlarm`, `/Notification` | Entity, `EfRuleStore`, `EfContactStore`, migration `AlarmRules` (Up + Down) |
| `Server/EventAlarm`, `/Notification` | Cầu nối giao diện, nơi lưu trong bộ nhớ cho `--no-db` / `--legacy-db` (**cùng luật**), adapter danh mục thiết bị / camera |
| `Server.Ui` | `Data/Rules.cs`, `Data/Contacts.cs`, `Pages/RulesPage.cs` + hộp thoại, `Pages/NotificationsPage.cs` (tab Danh bạ) |

Ghi: trạng thái bất biến → hàm thuần áp luật → so khác biệt → một giao dịch kèm `audit_log` → công bố. `revision` lệch hoặc commit không rõ ⇒ đọc lại. Chưa nạp ⇒ từ chối ghi.
Danh mục tham chiếu chưa nạp ⇒ để khoá ngoại quyết định, không coi là "không có".

### 3.2 Luật gồm gì (theo form CMS cũ)

| Nhóm | Trường |
|---|---|
| Chung | Tên (bắt buộc, duy nhất không phân biệt hoa / thường; gợi ý `AL_<tên kênh>`) · Ưu tiên 0–4 · Bật / tắt · Ghi chú |
| Đầu vào | Thiết bị + **một** kênh DI |
| Điều kiện | **Khi ARM** / **Luôn báo** · Thời gian tối thiểu giữa hai lần cảnh báo (1–100 s, mặc định 5) · Thời gian có hiệu lực: **Cả ngày** hoặc Từ – Đến (qua nửa đêm được; Từ = Đến không lưu được), theo giờ máy Server |
| Hành động | Nhấp nháy + nhảy tới bản đồ · Phát âm thanh · Camera ≤ 4: hiện hình, chụp ảnh, ghi clip · Gọi preset (1–20) / chạy tour (1–8), cần có camera · Output: danh sách DO + "Thời gian tác động tối thiểu" (30–86400 s, mặc định 60) + "Giữ đến khi hết tín hiệu" · Người nhận (mỗi người tích Email / SMS / Zalo) |

### 3.3 Bộ quyết định (`RuleEngine`, hàm thuần)

Vào: thay đổi đầu vào (bình thường / bất thường, có phải lần đọc nền), trạng thái ARM của Site (ARM / DISARM / **Không rõ**), đang bỏ qua hay không, thời điểm, lần chạy gần nhất của từng luật.
Ra: từng luật **chạy / không chạy kèm lý do**, hành động của từng luật theo thứ tự, mốc chạy mới.

| # | Quy tắc | Kịch bản | So với CMS cũ |
|---|---|---|---|
| 1 | Lần đọc nền bất thường ⇒ "Bất thường khi khởi động", không luật nào chạy (kể cả Luôn báo) | KB-07 | Giữ |
| 2 | Đổi trạng thái thấy khi kết nối lại ⇒ như thay đổi thường | KB-08 | Giữ |
| 3 | Đang bỏ qua ⇒ chỉ ghi sự kiện | KB-48 | Giữ |
| 4 | DISARM: luật Khi ARM không chạy; luật Luôn báo vẫn chạy | KB-02, 03 | Luôn báo là mới |
| 5 | ARM **Không rõ** ⇒ luật Khi ARM vẫn chạy, kèm nhãn "ARM không rõ" | — | Mới (quy tắc Unknown) |
| 6 | Luật tắt / ngoài khung giờ ⇒ không chạy | KB-29 | Giữ |
| 7 | Chưa quá thời gian tối thiểu kể từ lần **chạy** trước ⇒ bỏ qua; lần bị bỏ qua không kéo dài mốc; đồng hồ lùi ⇒ không bỏ qua | KB-28 | Giữ; hết lỗi L-02, L-08 |
| 8 | Nhiều luật chạy ⇒ ưu tiên lớn trước, cùng ưu tiên theo tên rồi id; mỗi luật hành động riêng | KB-27 | Giữ |
| 9 | Về bình thường ⇒ không luật nào chạy, không tắt còi; chỉ báo "hết tín hiệu" cho output có tích giữ | KB-06, 43 | Giữ |
| 10 | Không có luật ⇒ chỉ ghi sự kiện, nêu "chưa có luật" | — | Giữ |

- Theo hợp đồng ADR 0007: `PointChange` → quy đổi bằng NO / NC; `IsBaseline` → #1 (cũng xảy ra khi đổi Host / Port hoặc tắt rồi bật lại). "Chưa rõ" đến từ `ConnectionStatusChange`, không
  phải thay đổi đầu vào. Đổi NO / NC trong cấu hình **không** được tính là chuyển trạng thái (ghi vào G1-I1).
- Chỉ xét **lúc chuyển trạng thái** như CMS cũ: đầu vào đã bất thường từ trước khung giờ, trước khi ARM hoặc trước khi bật luật ⇒ không báo tới lần chuyển kế tiếp. Kiểm "sẵn sàng" khi ARM: G1-A5.
- Ghi cho G1-A5: nhiều luật cùng giữ một output thì tính yêu cầu giữ theo (output, luật) — một luật hết giữ không được tắt output luật khác còn giữ. "Hết tín hiệu" xét **trạng thái hiện tại** của đầu
  vào khi đã đủ thời gian tối thiểu, không xét lần chuyển — tín hiệu nảy 1→0→1 (lần sau bị bỏ qua theo #7) không làm tắt sớm.

### 3.4 ARM theo Site

Site của đầu vào = Site của thiết bị. Thiết bị **chưa có Site** thuộc nhóm ARM riêng "Chưa có site", có trạng thái xác định — **không** phải "Không rõ" (nếu coi là không rõ thì luật Khi ARM
báo cả giờ làm việc). "Không rõ" chỉ khi chưa xác định được trạng thái; G1-A5 phải nạp xong ARM rồi mới xử lý tín hiệu. Đợt này Thử luật chọn trạng thái bằng tay.

### 3.5 "Cần xem lại"

Tính lại từ trạng thái hiện tại, không lưu: thiết bị của đầu vào hoặc output đã xoá / tắt; camera đã xoá / tắt; người nhận đã **xoá** / tắt hoặc thiếu số, email, Zalo của kênh được tích;
danh mục tham chiếu chưa nạp ⇒ "chưa kiểm được" (không phải lỗi). Luật không có hành động là hợp lệ (chỉ ghi báo động), không cảnh báo.

### 3.6 CSDL — migration `AlarmRules`

`contacts` (xoá mềm), `alarm_rules` (đầu vào nằm ngay trong bảng: `device_id, kind = 'DI', channel_index`), `alarm_rule_outputs`, `alarm_rule_cameras`, `alarm_rule_recipients`.
Mọi bảng chính có `revision`; bảng con thay nguyên khối, chỉ khi `revision` luật còn khớp. Unique tên luật. CHECK: ưu tiên 0–4, rearm 1–100, Từ ≠ Đến, loại kênh, người nhận có ≥ 1 kênh gửi.

- **Luật xoá hẳn** như CMS cũ (hỏi trước, gợi ý "Tắt thay vì xoá", ghi nhật ký). Không có khôi phục luật.
- **Xoá kênh DI ⇒ xoá luật của kênh; xoá kênh DO ⇒ gỡ output đó khỏi luật** (khoá ngoại CASCADE). Hộp xoá kênh / thiết bị hiện đúng số luật (`DeleteImpact.Rules`, `ChannelDeleteImpact.Rules`
  đang cứng 0); nhật ký xoá kênh ghi tên luật mất theo; lưu xong danh mục luật đọc lại. Đổi mã hiệu làm mất kênh cũng vậy (hiện chỉ có một mã hiệu nên chưa xảy ra).
- Thiết bị xoá mềm ⇒ luật giữ nguyên, hiện "Cần xem lại", khôi phục thiết bị là chạy lại. Camera cũng vậy.
- Người nhận đang dùng trong luật ⇒ không xoá được (`ContactInUse`), muốn ngừng thì tắt.

### 3.7 Giao diện

```
 Luật cảnh báo    [ Luật ] [ Đầu vào chưa có luật (3) ]
 + Thêm luật   Sửa   Sao chép sang đầu vào khác…   Xoá   Thử luật   Khác ▾         Tìm…
 (Tất cả 12) (Đang bật 10) (Đã tắt 2) (Cần xem lại 1)        Site ▾   Thiết bị ▾   Ưu tiên ▾
 STT  Đầu vào          Tên luật       Ưu tiên  Điều kiện   Có hiệu lực       Hành động                  Trạng thái
 1    Kho 1 / DI0      AL_Cửa kho     3        Khi ARM     22:00 – 06:00     Âm thanh, 2 camera, 1 DO   ● Đang bật
 2    Trực / DI5       AL_Khẩn cấp    4        Luôn báo    Cả ngày           3 người nhận, 1 DO         ● Đang bật ⚠
```

- **Hộp Thêm / Sửa luật**: 3 tab Chung (kèm đầu vào, điều kiện, thời gian) · Hành động · Người nhận. Hỏi trước khi bỏ thay đổi chưa lưu. ⚠ là dấu "Cần xem lại", tách khỏi bật / tắt.
- **Sao chép sang đầu vào khác…**: lưới tích chọn DI chưa có luật (mặc định cùng thiết bị, đổi được sang thiết bị khác), nguyên khối, tên `AL_<tên kênh>` tự thêm tên thiết bị khi trùng.
- **Đầu vào chưa có luật**: chọn nhiều DI → "Tạo luật…" mở hộp luật một lần, lưu ra mỗi DI một luật.
- **Khác ▾**: sửa hàng loạt (bật / tắt, ưu tiên, điều kiện, thời gian, thêm / bớt người nhận), chọn cột.
- **Hộp Thử luật** (dùng bản **đã lưu**): chọn đầu vào, bất thường / bình thường / lần đọc nền, ARM / DISARM / Không rõ, bỏ qua, thời điểm, lần chạy trước cách đây N giây → từng luật **Chạy / Không chạy
  + lý do** và hành động sẽ thực hiện. Đầu hộp ghi "Chỉ thử, không gửi và không điều khiển gì".
- **Trang Thông báo** thành trang thật: tab **Danh bạ** (tên, điện thoại, email, Zalo ID, bật, ghi chú, số luật đang dùng); tab Email / SMS / Zalo ghi "sẽ làm". Nút [+] thêm nhanh người nhận
  trong hộp luật cần `notifications.manage`.
- `--no-db` có luật mẫu; `--legacy-db` **không** tạo luật mẫu (thiết bị mẫu không tồn tại).
- Dùng lại `UiGrid`, `FormGrid`, `StatusChip`, `TabHeader`, `SitePicker`, `UiIcons`. Không thêm gói NuGet.

### 3.8 Dữ liệu cá nhân

Số điện thoại, email, Zalo ID không ghi vào log và nhật ký thao tác (chỉ ghi tên). Liên kết server (ADR 0008): không đưa danh bạ ra `/federation/v1`; luật bị xoá cần tombstone khi làm LK.

## 4. Các bước

| Bước | Nội dung | Ước lượng |
|---|---|---|
| **LCB-01** | Core: luật, danh bạ, hai service, "Cần xem lại" | 13 tệp, 1 100 dòng |
| **LCB-02** | `RuleEngine`, khung giờ; test bảng kịch bản theo mã KB | 4 tệp, 600 dòng |
| **LCB-03** | Migration, `EfRuleStore`, `EfContactStore`, luật theo kênh bị xoá, số luật ở hộp xoá, nối hook trong `DemoEnvironment` | 12 tệp, 1 200 dòng |
| **LCB-04** | Trang Thông báo: tab Danh bạ | 7 tệp, 900 dòng |
| **LCB-05** | Trang Luật: danh sách, hộp luật, sao chép, đầu vào chưa có luật, sửa hàng loạt, nối `Program`. **Dừng cho chủ dự án F5** | 13 tệp, 2 600 dòng |
| **LCB-06** | Hộp Thử luật; hồ sơ review `docs/reviews/<ngày>-luat-canh-bao/`; cập nhật tài liệu mục 7 | 6 tệp, 600 dòng |

Mỗi phiếu tự build + test xanh, ghi Kết quả; không commit khi chưa được yêu cầu. Từ LCB-03 CSDL dev phải **Cập nhật lược đồ**.
**Trước LCB-03 / 05:** cây làm việc có 6 tệp CAM-05 chưa commit (có `Strings*.resx`, `CamerasPage.cs`) — nên commit trước để không lẫn hai việc.

**Tệp có sẵn phải sửa:** `CmsDbContext.cs` + snapshot, `DemoDeviceCatalog.cs` (hook đếm luật, tên luật vào nhật ký, báo kênh đã xoá), `DeviceDialogs.cs`, `CamerasPage.cs`
(số luật khi xoá camera), `UiServices.cs`, `UiOperation.cs`, `PageCatalog.cs`, `UiPreferences.cs`, `DemoEnvironment.cs`, `Program.cs`, `Demo/README.md`, resx VI / EN; test `DatabaseTests.cs`
(danh sách bảng; ca Down / Up của `_Devices`, `_Cameras` thêm `_AlarmRules` phía sau), `PreferencesAndFormatTests.cs`.

## 5. Kiểm chứng

- `dotnet build CmsAlarmNext.sln` 0 cảnh báo, `dotnet test CmsAlarmNext.sln`, dùng `--artifacts-path` thư mục tạm.
- **Bộ quyết định (đợt này):** KB-01, 02, 03, 06, 07, 08, 27, 28, 29, 30, 43, 48 — tên test ghi mã KB. Thêm: ARM không rõ; chưa có site ≠ không rõ; lần bị bỏ qua không kéo dài mốc; đúng N giây và quá N giây;
  đồng hồ lùi; khung qua nửa đêm ở hai biên; cùng ưu tiên ra thứ tự ổn định; hỏi hai lần ra cùng kết quả.
- **Để phiếu khác:** KB-04 (không còn cờ tắt kênh — tắt luật), KB-05, 11–15, 42, 45–47 ⇒ G1-A4 / A5; KB-50, 51 ⇒ bản đồ.
- **Danh mục:** thiếu quyền / chưa nạp / `revision` lệch ⇒ từ chối; đầu vào là DO hoặc không có ⇒ từ chối; tên trùng; quá 4 camera; preset không có camera; sao chép / tạo hàng loạt một dòng lỗi ⇒ không lưu gì;
  xoá kênh ⇒ luật mất ở bộ nhớ lẫn CSDL; sửa luật vừa bị xoá theo kênh ⇒ báo lỗi, không tạo lại.
- **Phá thử** từng phiếu: sửa hỏng điều kiện chính, test phải đỏ.
- **Ui:** dựng trang ở VI / EN, không khoá thô, icon; ảnh harness các tab và hộp thoại.
- **PostgreSQL** (`cmsnext_test_a` bị xoá sạch): **hỏi trước khi chạy** — CASCADE khi xoá kênh, Down / Up, hai nơi sửa cùng luật.
- **Chủ dự án F5:** cập nhật lược đồ, tạo luật, sao chép sang DI khác, Thử luật, xoá kênh có luật, tắt người nhận.
- **Không kiểm được đợt này:** tín hiệu ADAM thật, gửi tin, output, âm thanh, hình, độ trễ.

## 6. Cần chủ dự án duyệt

| # | Vấn đề | Đề xuất |
|---|---|---|
| L1 | ARM (#3) và Danh bạ (#4) khác CMS cũ | **Giữ như đã chọn** (ARM theo Site, Danh bạ). Muốn theo CMS cũ cả hai thì ghi lại đây |
| L2 | Tên menu | "Luật báo động" → **"Luật cảnh báo"** (EN giữ "Alarm rules"); "báo động" vẫn dùng cho vụ việc |
| L3 | ARM Không rõ | Luật Khi ARM vẫn báo kèm nhãn (mục 3.3 #5) |
| L4 | Xoá kênh có luật | Xoá luôn luật của kênh, hộp xoá nêu số luật (mục 3.6). Hệ quả: người chỉ có `devices.manage` xoá kênh là mất luật kèm theo dù không có `rules.manage` |
| L5 | Âm thanh | Đợt này chỉ ô tích; chọn tệp và thời lượng (Q-D5) khi WPF phát thật |
| L6 | Hai ô output "Thời gian tác động tối thiểu", "Giữ đến khi hết tín hiệu" (Q-D6) — CMS cũ có ô nhưng không chạy | Giữ ô, có tác dụng thật từ G1-A5 |
| L7 | Danh bạ khi chưa đăng nhập | Che bớt số điện thoại / email / Zalo (`09••••123`) |

## 7. Tài liệu sửa khi duyệt

`Ke-hoach-giao-dien-server.md` (4.2 dòng 4 và 6; mục 6: ARM theo Site; tách GD-04) · `Lo-trinh-trien-khai.md` (G1-A3 phần đã làm, G1-A5 theo Site) ·
`Kich-ban-nghiep-vu-ban-cu.md` (KB-27: 0–4, "Giữ"; KB-28: "Giữ tới khi có vụ báo động"; KB-35: kèm mở camera; L-12 thêm `OutputActiveTime`; thêm L-14, L-15; Q-D3…Q-D7) · `docs/README.md`.

## 8. Tự review vòng 1 (Claude, 2026-11-24) — cách xử lý

| Mã | Mức | Tóm tắt | Xử lý |
|---|---|---|---|
| S1.1 | P1 | Camera chung cho luật nhiều đầu vào | Hết — mỗi đầu vào luật riêng |
| S1.2 | P1 | Luật xoá mềm làm kênh kẹt | Sửa — luật xoá hẳn |
| S1.3 | P1 | Giữ output sai khi nhiều đầu vào / tín hiệu nảy | Phần nhiều đầu vào trong một luật hết; phần chung output giữa các luật và tín hiệu nảy ghi vào G1-A5 (3.3) |
| S1.4 | P1 | Gộp che vụ mới | Hết — về lại "bỏ qua trong N giây" của CMS cũ, trần 100 s |
| S1.5 | P1 | Thiết bị chưa có Site báo 24/7 | Sửa — nhóm ARM "Chưa có site" (3.4) |
| S1.6 | P2 | Thiếu hiện camera, ghi clip | Sửa (3.2) |
| S1.7 | P2 | Luôn báo bị nuốt ở lần đọc nền | Giữ như CMS cũ (3.3 #1), hạn chế đã biết |
| S1.8 | P2 | Đầu vào bất thường từ trước khung giờ | Giữ như CMS cũ, ghi rõ (3.3) |
| S1.9 | P2 | Bỏ rơi tự tắt còi | Sửa — ghi vào G1-A5 (mục 1) |
| S1.10 | P2 | Không bám ADR 0007 | Sửa (3.3) |
| S1.11 | P3 | Các chi tiết sai / thiếu | Sửa |
