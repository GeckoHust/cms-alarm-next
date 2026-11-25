# LCB-05 — Trang Luật cảnh báo (thiết kế giao diện, kèm hộp Thử luật của LCB-06) — 2026-11-24

Trạng thái: **Chờ chủ dự án F5** (chủ dự án giao "Claude viết" 2026-11-24, theo thiết kế Codex đã sửa K1–K10; Claude làm xong 2026-11-25). Codex chưa review mã.
Loại: Giao diện
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`; `docs/Ke-hoach-luat-canh-bao.md` mục 1, 2, 3.2–3.5, 3.7, 3.8, 6 (đã duyệt); phiếu LCB-01…04 (Kết quả). Nền có sẵn: `RuleCatalogService`, `RuleWarnings`, `RuleEngine`, `AlarmCatalogs`, `ContactCatalog`.

## 0. Chốt khi giao (ưu tiên hơn các mục dưới khi khác nhau)
Theo `docs/thiet-ke/luat-canh-bao/thiet-ke.md` (Codex, LCB-05a) đã áp K1–K10; hộp Thử luật (mục 5) để LCB-06.

| Mã | Áp dụng |
|---|---|
| K1 | Khung chi tiết **gập sẵn** (nút Chi tiết, hoặc Enter ở lưới); ô tìm trên hàng lệnh; dải "chỉ lưu cấu hình" một dòng, chỉ ở trang |
| K2 | Hộp luật 820 × 620 kéo giãn được, `FormGrid` hai cột; tab Chung thấy hết, không cuộn ở 100 % |
| K3 | Cột Trạng thái một dòng: bật / tắt, ▲ lý do đầu tiên (+n), ? chưa kiểm hết; rê chuột hoặc khung chi tiết xem đủ |
| K4 | Không chặn xoá luật khi chưa đọc được thiết bị; "n đầu vào sẽ không còn luật" tính từ chính danh mục luật |
| K5 | Đầu vào chọn bằng hai ô Thiết bị → Kênh, kèm nút **Tìm…** (tìm theo mọi chữ: thiết bị, kênh, site, địa chỉ). Ô chọn tự nhảy theo chữ đầu; không tự chọn kênh đầu tiên |
| K6 | `IntBox` thêm sự kiện `Adjusted` và `IsTextAccepted` (không đổi hành vi cũ): rời ô bị kẹp thì nói rõ, Enter ngay trong ô sai thì lõi từ chối chứ không lưu số cũ |
| K7 | Chip và "x / y" đếm cả danh mục như ba trang đã có |
| K8 | Không đụng `MainForm` |
| K9 | Trong hộp chỉ ghi "chưa chạy thật" ở tab Hành động và tab Người nhận |
| K10 | Tab đang chọn có gạch chân; luật mới ưu tiên 0 |

Nhận thêm từ bản Codex: chip "Chưa kiểm hết"; chữ Có / Chưa có địa chỉ; không hiện ghi chú danh bạ; "Luôn báo" ghi rõ các điều kiện vẫn chặn; đếm mục chọn ngoài bộ lọc; hộp Xoá kênh nêu tên luật bị xoá.
**Bỏ ô "Chọn thư mục ảnh"** của CMS cũ (chủ dự án chốt 2026-11-25, Q1): nơi lưu ảnh / clip do Server quyết, làm cùng G1-A5. Không làm: hộp xem trước khác biệt ở sửa hàng loạt (M8), lưới luật trong hộp xoá kênh (M10 — thay bằng dòng tên).

## 1. Nguyên tắc
- Cùng kiểu trang Thiết bị / Camera / Danh bạ (ảnh trong hồ sơ review): thanh lệnh một nút chính, chip có số đếm, lưới ảo, dòng trạng thái, nút chỉ tắt khi đang bận — chọn sai thì báo ở dòng trạng thái.
- Form không chứa luật: đọc / ghi qua `IRuleCatalog` mới (bọc `RuleCatalogService`), lỗi hiện đúng ô theo `RuleProblem.Field`.
- "Chưa biết" hiện khác "không có" và khác "hỏng".
- Xem tự do; mọi thao tác ghi cần đăng nhập và `rules.manage`, hỏi lại trước khi ghi (phiên có thể hết khi hộp đang mở).

## 2. Trang

```
 Luật cảnh báo    [ Luật ]  [ Đầu vào chưa có luật (3) ]
 ──────────────────────────────────────────────────────────────────────────────────────────────────────────────
 [+ Thêm luật] [Sửa] [Sao chép sang đầu vào khác…] [Thử luật]    [Xoá] [⋮ Khác ▾]                    Tìm…
 (Tất cả 12) (● Đang bật 10) (● Đã tắt 2) (▲ Cần xem lại 1)          Site ▾   Thiết bị ▾   Ưu tiên ▾
 STT  Đầu vào                      Tên luật       Ưu tiên  Điều kiện   Có hiệu lực     Hành động              Trạng thái
 1    Kho 1 / DI0 · Cửa chính      AL_Cửa chính      3     Khi ARM     22:00 – 06:00   Âm thanh, 2 camera     ● Đang bật
 2    Trực / DI5 · Nút khẩn        AL_Khẩn cấp       4     Luôn báo    Cả ngày         3 người, 1 output      ● Đang bật  ▲ Camera đã xoá
 ──────────────────────────────────────────────────────────────────────────────────────────────────────────────
 Đang hiện 12 / 12 luật · Đã chọn 1
```

| Phần | Thiết kế |
|---|---|
| Cột | Như trên; ẩn mặc định: Site, Thời gian tối thiểu, Ghi chú. Chọn cột, cột + chiều sắp xếp được nhớ (`UiPreferences.Rules`). Mặc định sắp theo đầu vào rồi ưu tiên lớn trước |
| Đầu vào | `thiết bị / DIn · tên kênh`; kênh không còn hoặc chưa nạp danh mục thiết bị ⇒ `(không còn)` / `DIn (chưa đọc được thiết bị)` |
| Hành động | Tóm tắt: Bản đồ, Âm thanh, n camera, preset, tour, n output, n người; trống ⇒ "Chỉ ghi báo động" (hợp lệ, không cảnh báo) |
| Trạng thái | ● Đang bật / Đã tắt. Có vấn đề ⇒ thêm **▲ + lý do đầu tiên** (màu cam), rê chuột xem đủ. Có tham chiếu chưa kiểm được ⇒ chữ xám "chưa kiểm được hết", không ▲, không tính vào chip |
| Chip Cần xem lại | Đếm luật có ≥ 1 cảnh báo (kể cả luật đã tắt); bấm để lọc |
| Lọc Site | Theo site của thiết bị đầu vào; có mục "(Chưa có site)" |
| Khác ▾ | Bật · Tắt · Sửa hàng loạt… · Chọn cột ▸ |
| Phím | Ctrl+N thêm, F2 sửa, Delete xoá, Ctrl+F tìm, Ctrl+Shift+C sao chép sang đầu vào khác. Enter không xoá |
| Chọn nhiều | Sửa / Sao chép / Thử luật cần đúng 1; Xoá / Bật / Tắt / Sửa hàng loạt nhận nhiều |
| Tìm | Tên luật, tên thiết bị, tên kênh, ghi chú, tên camera / người nhận trong luật (không tìm trong số / email) |

**Tab "Đầu vào chưa có luật (n)"**: lưới Thiết bị · Kênh · Tên kênh · Site · NO / NC; lọc Site, ô tìm; chọn nhiều → **[Tạo luật…]** mở hộp luật một lần, lưu mỗi đầu vào một luật.
Không gồm thiết bị đã xoá; thiết bị đang tắt vẫn hiện (chữ mờ) và vẫn tính vào n. Danh mục thiết bị hoặc luật chưa nạp ⇒ tiêu đề tab "(?)", lưới trống kèm lý do.

## 3. Hộp Thêm / Sửa luật (`RuleEditorDialog`, 760 × 600, kéo giãn được)

```
 [ Chung ]  [ Hành động (3) ]  [ Người nhận (2) ]          ← số = đã chọn; ● đỏ = tab có ô lỗi
 ── Thông tin ────────────────────────────────────────────────────────────────
   Tên *        [AL_Cửa chính_______________________]   Ưu tiên [ 0 ▾]   [x] Đang bật
 ── Đầu vào ──────────────────────────────────────────────────────────────────
   Thiết bị *   [Kho 1 ▾ (gõ để tìm)]                   Kênh *  [DI0 · Cửa chính (NC) ▾]
                Đầu vào này đã có 1 luật khác: AL_Ban ngày
 ── Khi nào báo ──────────────────────────────────────────────────────────────
   Điều kiện    (•) Khi ARM — theo Site "Kho Hà Nội"     ( ) Luôn báo (24 giờ, kể cả khi DISARM)
   Có hiệu lực  (•) Cả ngày   ( ) Từ [22:00:00] đến [06:00:00]   qua nửa đêm: tới 06:00:00 hôm sau
   Nghỉ tối thiểu giữa hai lần cảnh báo [5] giây (1–100)
 ── Khác ─────────────────────────────────────────────────────────────────────
   Ghi chú      [______________________________________________]
                                                              [Huỷ]  [Lưu]
```

- **Tên** tự điền `AL_<tên kênh>` khi chọn kênh, trừ khi người dùng đã tự gõ. Thêm mới mặc định như CMS cũ: ưu tiên 0, đang bật, 5 giây, output 60 giây, không tích hành động nào,
  kể cả Nhấp nháy bản đồ (chủ dự án chốt 2026-11-24). Khi ARM và Cả ngày là mặc định mới (CMS cũ: một cờ ARM, 00:00:00–23:59:59).
- **Ưu tiên** 0–4, hiện "4 — cao nhất" … "0 — thấp nhất".
- **Thiết bị**: ô gõ để tìm, nhóm theo site, kèm địa chỉ khi trùng tên; không có thiết bị đã xoá (trừ thiết bị đang dùng của luật đang sửa, ghi "đã xoá"). **Kênh**: chỉ DI của thiết bị đó.
- **Điều kiện**: nêu rõ site đang áp; thiết bị chưa có site ⇒ "nhóm Chưa có site". Đổi thiết bị ⇒ đổi dòng này.
- **Có hiệu lực**: Từ = Đến ⇒ báo ngay tại chỗ, không lưu được. Bấm "Từ–đến" điền sẵn 22:00:00 – 06:00:00.
- Tạo cho nhiều đầu vào: ô Tên và Đầu vào thay bằng "Sẽ tạo n luật: AL_…, AL_…, …" (bấm xem hết); lỗi theo dòng hiện trong hộp, không tạo gì.

**Tab Hành động**

```
 ── Trên màn hình ──   [ ] Nhấp nháy và nhảy tới bản đồ        [ ] Phát âm thanh (chọn tệp: làm sau)
 ── Camera (2/4): hiện hình, chụp ảnh, ghi clip ──────────────────────────────
    Cổng chính · Hikvision                                         [Thêm camera…]
    Sân sau · Dahua   ▲ camera đã tắt                              [Bỏ]
    [ ] Gọi preset [1]   [ ] Chạy tour [1]      áp cho mọi camera đã chọn; chưa có camera thì hai ô này mờ kèm lý do
 ── Output (1) ───────────────────────────────────────────────────────────────
    Kho 1 / DO0 · Còi                                              [Thêm output…]  [Bỏ]
    Thời gian tác động tối thiểu [60] giây (30–86400)   [ ] Giữ đến khi hết tín hiệu
    Cấu hình được lưu; bật output thật làm ở đợt sau.
```

**Tab Người nhận**

```
   Tên                  Email   SMS   Zalo    Ghi chú
   Trực ban ca đêm       [x]    [x]   [–]     chưa có Zalo ID
   Nhân viên nghỉ phép   [ ]    [x]   [ ]     ▲ đang tắt trong danh bạ
   [Thêm từ danh bạ…]  [Bỏ]  [+ Người mới]                       Chưa gửi gì: kênh gửi làm ở đợt sau.
```
- Chỉ hiện **có / chưa có** địa chỉ, không hiện số / email / Zalo ID (người sửa luật không cần `notifications.manage`). `[–]` = người này chưa có địa chỉ: vẫn tích được, luật hiện "Cần xem lại".
- Thêm người mặc định tích mọi kênh người đó có. Người đã xoá không chọn được; người tắt chọn được kèm dấu ▲.
- **[+ Người mới]** cần `notifications.manage`, mở hộp Người nhận có sẵn; không có quyền ⇒ báo, không mở.

**Lưu, đóng, xung đột**
- Lưu: kiểm ở lõi; lỗi ⇒ chuyển tới tab có ô lỗi đầu tiên, viền ô đỏ, dòng lỗi ở dưới; giữ nguyên dữ liệu đã nhập.
- Đóng khi có thay đổi chưa lưu ⇒ hỏi "Bỏ thay đổi?" (mặc định Không).
- "Vừa được sửa ở nơi khác" ⇒ giữ hộp mở, thêm nút **[Tải bản mới]** (hỏi trước vì mất phần đang nhập). Luật vừa bị xoá (theo kênh hoặc người khác) ⇒ báo, chỉ còn Đóng.

## 4. Hộp khác

| Hộp | Thiết kế |
|---|---|
| **Sao chép sang đầu vào khác** (820 × 620, như `AddVmsChannelsDialog`) | Đầu hộp: tóm tắt luật nguồn. Lưới tích: Thiết bị · Kênh · Site · **Tên luật sẽ đặt** (tính trước, không trùng trong lô). Mặc định lọc cùng thiết bị, đổi được sang mọi thiết bị. Chỉ đầu vào chưa có luật. "Chọn tất cả đang hiện", "Đã chọn n". Nút "Sao chép n luật". Một dòng lỗi ⇒ không tạo gì, lỗi ghi ở dòng đó |
| **Sửa hàng loạt** | Tích trường cần đổi: Đang bật, Ưu tiên, Điều kiện, Nghỉ tối thiểu, Có hiệu lực, Thêm người nhận, Bớt người nhận. Không tích gì ⇒ báo. Đầu hộp "Đổi cho n luật" |
| **Xoá luật** | "Xoá hẳn n luật? Không khôi phục được." + tên (5 đầu) + **Tắt thay vì xoá** + nút đỏ "Xoá n luật". Enter không xoá |
| **Xoá kênh** (sửa hộp có sẵn) | Tách hai số: "n luật sẽ bị xoá", "m luật mất output" (`ChannelDeleteImpact` đang gộp một số). Chưa biết ⇒ "Chưa đọc được danh mục luật — chưa cho xoá kênh", nút xoá tắt |
| **Xoá camera** (sửa hộp có sẵn) | Thêm "n luật đang dùng sẽ cần xem lại" (xoá mềm, luật giữ nguyên) |

## 5. Hộp Thử luật (làm ở LCB-06; thiết kế kiểm luôn)

```
 Thử luật — chỉ thử, không gửi và không điều khiển gì. Dùng bản luật đã lưu.
   Đầu vào   [Kho 1 / DI0 · Cửa chính ▾]        Tín hiệu  (•) Bất thường  ( ) Bình thường   [ ] Lần đọc nền (lúc khởi động)
   ARM       (•) ARM ( ) DISARM ( ) Không rõ     [ ] Đầu vào đang bỏ qua
   Thời điểm [24-11-2026 22:30:00]  [Bây giờ]    Lần cảnh báo trước  ( ) chưa có  (•) cách đây [3] giây
 ──────────────────────────────────────────────────────────────────────────────
   Thứ tự  Luật          Kết quả        Lý do                                          Hành động sẽ thực hiện
   1       AL_Khẩn cấp   ● Chạy         ARM không rõ — vẫn báo kèm nhãn                 3 người (2 SMS, 1 Email), 1 output
   2       AL_Cửa        ○ Không chạy   Ngoài khung giờ 08:00–17:00; mới cảnh báo 3 s   —
   Đầu vào chuyển bất thường, 1 / 2 luật chạy.   Hết tín hiệu: —
```
- Mở từ trang Luật (điền sẵn đầu vào của luật đang chọn). Đổi ô nào tính lại ngay. Hiện **mọi** lý do (`RuleBlock`). Đầu vào chưa có luật ⇒ "Chưa có luật: chỉ ghi sự kiện".
- Luật đang "Cần xem lại" ⇒ dòng kết quả kèm ▲ (quyết định vẫn tính, hành động hỏng ghi rõ).

## 6. Đối chiếu form CMS cũ (`AlarmProperty`)

| Ô cũ | Bản mới |
|---|---|
| Tên, Ưu tiên, Thiết bị / Input, Từ–đến, Thời gian tối thiểu giữa hai lần, Ghi chú | Tab Chung |
| Ngừng hoạt động | Đảo nghĩa thành "Đang bật" |
| Nhấp nháy trên bản đồ; Phát âm thanh | Tab Hành động; ô Nhấp nháy ở CMS cũ không có tác dụng (luôn làm — KB-31, L-12), bản mới có tác dụng thật và **không tích sẵn** (chủ dự án chốt) ⇒ luật mới chỉ nhấp nháy khi được tích. **Chọn tệp** âm thanh để sau (L5) |
| Chụp ảnh từ camera (tối đa 4) | Camera ≤ 4, ghi rõ "hiện hình, chụp ảnh, ghi clip" (CMS cũ làm cả ba) |
| Chọn thư mục ảnh | Bỏ ô: nơi lưu ảnh / clip do Server (G1-A5) — chủ dự án chốt 2026-11-25 |
| Preset, Tour | Giữ, cần có camera |
| Email / Số ĐT / Zalo ID gõ tay | Tab Người nhận từ Danh bạ |
| Điều khiển đầu ra, Thời gian tác động, Giữ trạng thái | Giữ |
| Cho phép dùng thẻ, Điều khiển đèn chiếu sáng | Bỏ (đã chốt) |
| Sao chép cho các đầu vào khác… | Giữ, thêm sang thiết bị khác |

## 7. Trạng thái chưa nạp

| Chưa đọc được | Trang | Hộp luật |
|---|---|---|
| Luật | Dòng trạng thái báo, mọi lệnh ghi bị từ chối | Không mở |
| Thiết bị | Cột Đầu vào "chưa đọc được thiết bị"; tab chưa có luật "(?)" | Mở sửa được, không đổi được đầu vào; thêm mới báo chưa đọc được |
| Camera / danh bạ | Không ▲; "chưa kiểm được hết" | Tham chiếu đang có hiện "chưa đọc được"; không thêm được |

## 8. Cỡ dữ liệu và ngôn ngữ
- Mục tiêu 2 000 luật, 20 000 DI: dựng lại danh sách < 200 ms, không dựng lại khi không đổi; "Cần xem lại" tính theo phiên bản 4 danh mục.
- VI / EN; chữ hiển thị "Luật cảnh báo" (L2), EN giữ "Alarm rules". DPI 100 % và 150 %, cửa sổ 1280 × 760.

## Được sửa — CHỈ các tệp này
- Mới: `Server.Ui/Data/Rules.cs`, `Server.Ui/Localization/RuleFormat.cs`, `Server.Ui/Pages/{RulesPage, RulesPanel, RuleInputsPanel, RuleControls, RuleEditorDialog, RuleDialogs}.cs`; `Server/EventAlarm/RuleCatalog.cs`,
  `Server/Demo/DemoRules.cs`; test `Server.Ui.Tests/RulesPageTests.cs`
- Sửa: `Core/EventAlarm/UseCases/RuleCatalogService.cs` (`References`, `PreviewNames`); `Server.Ui`: `Data/{UiServices, Devices}.cs`, `Security/UiOperation.cs`, `Shell/PageCatalog.cs`, `Preferences/UiPreferences.cs`, `Controls/UiControls.cs`
  (`IntBox`), `Pages/{DeviceDialogs, CameraDialogs, CamerasPage, DevicesPage}.cs` (hai hộp xoá), `Resources/Strings*.resx`; `Server`: `Demo/{DemoDeviceCatalog, DemoEnvironment}.cs`, `Demo/README.md`, `Legacy/LegacyDeviceCatalog.cs`;
  test cũ theo hợp đồng mới: `RuleCatalogServiceTests`, `AlarmCatalogsTests`, `CamerasPageTests`, `ChannelManagementTests`, `ContactsPageTests`, `DevicesPageTests`, `EfDeviceStoreIntegrationTests`
- `docs/Ke-hoach-luat-canh-bao.md` — dòng trạng thái và một câu ở mục 1 (bỏ ô thư mục ảnh); phiếu này.

## Không được
Thêm gói NuGet; đổi lược đồ CSDL; đụng `MainForm`; gửi tin / điều khiển thiết bị; commit khi chưa yêu cầu; push.

## Tự kiểm
`dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test CmsAlarmNext.sln`; phá thử trên bản chép; ảnh VI và EN; đo 2 000 luật / 20 000 DI.

## Kết quả — người triển khai ghi
- Commit: `72f3799`, nhánh `main` (chủ dự án yêu cầu 2026-11-25, trước khi F5). Kiểm riêng bản commit: build 0 cảnh báo, test 1 217/1 217 (gồm MAP-01).
- Tệp đã sửa: đúng danh sách trên. `Strings*.resx`: thêm 235 khoá ở cuối tệp; đổi "Luật báo động" → "Luật cảnh báo" (2 chỗ, L2); bỏ khoá `Planned_Rules` không còn dùng.
- Quyết định nhỏ khi làm:
  - Ô nhập sai (giờ trống / sai / bằng nhau, số ngoài dải) được chuyển nguyên thành giá trị sai để **lõi từ chối**, không bao giờ thành "cả ngày" hay số cũ.
  - Tham chiếu đang dùng mà đã xoá / không còn vẫn giữ trong hộp (ghi "đã xoá", "không còn"); chưa đọc được danh mục thiết bị thì giữ nguyên đầu vào, không cho đổi.
  - Đang ghi thì không đóng được hộp; lỗi lúc ghi báo "chưa xác định đã lưu hay chưa". Luật bị xoá ở nơi khác ⇒ chỉ còn Đóng; bị sửa ⇒ "Tải bản mới" (hỏi trước).
  - Tạo cho nhiều đầu vào: lỗi của mẫu nêu một lần, lỗi riêng của đầu vào nêu theo dòng; không tạo gì khi có một dòng lỗi.
  - Sửa hàng loạt: chọn người thêm / bớt thì tự tích; tích mà chưa chọn ai ⇒ báo, không lưu "thành công" rỗng.
  - Luật mẫu chỉ dựng khi thiết bị cũng là mẫu (không trộn luật giả vào danh mục từ CSDL).
- Đã kiểm / kết quả: build cả solution 0 cảnh báo; `dotnet test` xanh (Core 375, Infrastructure 197, Server.Ui 503 — thêm 63).
  Phá thử trên bản chép 152 chỗ: 145 đỏ ngay; 1 cách phá không biên dịch được, viết lại (kèm thêm ca test) rồi đỏ; 4 lọt vì thiếu ca test (nhớ cột, ghi sở thích trang khác, lỗi theo dòng ở hộp sao chép, mã lỗi khi đổi hồ sơ làm mất kênh) — đã bổ sung, chạy lại cả 4 đỏ;
  2 lọt vì điều kiện thừa trong mã — đã bỏ. Một lượt bị ngắt giữa chừng, 73 chỗ chưa có kết quả đã chạy lại hết.
  Đo (Release, 3 334 thiết bị / 20 000 DI, 2 000 luật): dựng lại danh sách luật 20–28 ms, tab đầu vào 26–28 ms, mở hộp sao chép ≈ 100 ms, tích cả 18 000 đầu vào ≈ 60 ms.
  Ảnh harness (form ngoài màn hình, không chạy app thật) trang và 13 hộp ở VI và EN; qua ảnh đã sửa: hàng giờ cao 94 px, cột bị cắt chữ, chữ báo lỗi giờ bị cắt, hai danh sách người nhận mờ ở sửa hàng loạt.
- Chưa kiểm / lý do: chưa F5 trên CSDL thật (cần "Cập nhật lược đồ"), chưa thao tác chuột / bàn phím thật, chưa xem DPI 150 % thật, test PostgreSQL của luật không chạy lại (không đổi nơi lưu). Codex chưa review mã.
- Ghi nhận ngoài phạm vi (chưa sửa): ô chọn (`DarkComboBox`) khi tắt còn viền trắng bên trong — thấy ở mọi hộp sửa hàng loạt; một lần chụp khi máy đang chạy 6 tiến trình test, biểu tượng kiểu đặc của Font Awesome hiện ô vuông
  (nạp phông không được), các lần khác bình thường.

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
