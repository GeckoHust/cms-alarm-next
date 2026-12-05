# Kế hoạch — Module Bản đồ (sơ đồ mặt bằng: xem, sửa, trạng thái, báo động)

> Ngày: 2026-11-25 · Người lập: Claude · Trạng thái: **chủ dự án duyệt 2026-11-25** (mục 6: B1–B5 theo đề xuất). MAP-01 commit `01ea9b6`, chờ kiểm tra; MAP-02 commit `a9354af`, chờ kiểm tra; MAP-03 commit `95034ed`, chờ kiểm tra; MAP-04 tách hai nửa: 04a (nối dữ liệu) commit `0ef96c9`, 04b (trang xem + quản lý bản đồ) commit `3491497`; MAP-05 (chế độ Sửa + thêm bản đồ con) commit `a277d10`; chờ chủ dự án F5. MAP-06 (báo động, số mục ở hộp xoá) xong mã 2026-12-05, **chưa commit**, chờ chủ dự án F5. Chưa có Codex review.
> Phiếu: `tasks/MAP-01…06` (viết khi bắt đầu từng phiếu). Thay mục 7 của `Ke-hoach-giao-dien-server.md` (đợt GD-05) ở chỗ khác nhau.
> Căn cứ: CMS cũ `cms_alarm_x64` (commit `523de98`), VMSPro (`Ke-hoach-IO-tren-ban-do.md`), `Kich-ban-nghiep-vu-ban-cu.md` KB-31, 50, 51, 52, `Ke-hoach-luat-canh-bao.md`.

## 1. Bối cảnh

Trang "Bản đồ, giám sát" đang là trang khung (`PageCatalog.Map` → `PlannedPage` GD-05). Chưa có bảng bản đồ, chưa có bộ vẽ. Quyền `map.edit` đã khai báo sẵn.
Sau đợt này: dựng sơ đồ mặt bằng nhiều tầng, đặt đầu vào / đầu ra / camera / hàng rào, lưu CSDL, thấy trạng thái trực tiếp, báo động thì nhảy tới và nhấp nháy.

**Chủ dự án chốt 2026-11-25**

| # | Chốt | Hệ quả |
|---|---|---|
| 1 | **Mặt bằng trước**; bản đồ ngoài trời đợt sau | Dữ liệu chừa chỗ (cột `kind`), không làm toạ độ địa lý đợt này |
| 2 | Báo động: **làm sẵn, nguồn mẫu** | Đủ phần bản đồ qua một cổng nhận tín hiệu. `--no-db` có lệnh thử báo động giả; chạy CSDL thì im lặng tới khi có G1-A4 / A5 |
| 3 | **Bỏ đa giác khu vực và ARM trên bản đồ** đợt này | Khu vực đã bỏ (GD-02f), ARM theo Site (LCB) — quyết lại khi làm G1-A5 |
| 4 | Ảnh nền lưu **trong CSDL** | Như CMS cũ (`tblmap.picture`). Danh mục không được nạp kèm dữ liệu ảnh |

Nguyên tắc: chỗ nào không chốt khác thì **làm như CMS cũ**; chỉ bỏ lỗi đã biết (mục 2).

**Không làm đợt này:** bản đồ ngoài trời, đa giác, ARM / DISARM, bật / tắt đầu ra từ bản đồ (G1-A5), xem hình camera (vai trò Media chưa phát hình), bỏ qua đầu vào, xử lý vụ báo động
(Q-UI8), nhập sơ đồ từ CMS cũ (Migrator), vỏ WPF.

## 2. Điều kiểm được ở CMS cũ

| Điểm | Bằng chứng | Bản mới |
|---|---|---|
| Ảnh nền, biểu tượng DI / DO / camera, nhãn kéo được, cỡ nhãn 5–24 pt (mặc định 6,75), ẩn nhãn, cỡ icon 12–96 px (mặc định 24), 14 icon có sẵn + icon PNG tự thêm ≤ 128 px | `MapControl.cs`, `MapControl.Labels.cs`, `MapIconLibrary.cs`, `MapIcon.cs` | Giữ đủ. **Kế hoạch 21/11 chưa có** thư viện icon, kéo / ẩn nhãn (CMS cũ thêm sau) |
| Hàng rào: đường gấp khúc gắn một DI, dày 2–12 (mặc định 4), kéo đỉnh / cả đường / nhãn, thêm bớt điểm; có hàng rào thì **ẩn** biểu tượng của DI đó, xoá hàng rào thì hiện lại | `MapFence.cs`, `MapControl.Fence.cs:287-301` | Giữ |
| Thứ tự trạng thái hàng rào: bỏ qua → báo động đang giữ → mất kết nối → kích hoạt → bình thường | `GetFenceState` (`:255-285`) | Giữ, thêm **Chưa rõ** và **Đã tắt** (mục 3.4) |
| Biểu tượng (không phải hàng rào) **không xét mất kết nối**: thiết bị rớt mạng vẫn hiện xanh | `ZoneIcon.cs` không có `IsConnected` / `IsRunning` | **Sửa:** biểu tượng và hàng rào cùng một luật trạng thái |
| Giữ nhấp nháy: hàng rào theo `mapFlashingTime` (60 s, sàn 5 s), biểu tượng cố định 30 s | `MapControl.Fence.cs:231`, `ZoneIcon.timer_Tick` | **Một** thời gian giữ (mục 6 B3) |
| Nhảy sơ đồ: luôn nhảy, cờ của luật bị bỏ qua (KB-31) | `MainForm:902` | Theo cờ `FlashMap` của luật (LCB đã chốt) |
| Ảnh nền kéo giãn theo cửa sổ (méo); bộ lọc tệp không có PNG | `PictureBoxSizeMode.StretchImage`, `btnOpenFile_Click` | **Sửa:** giữ tỉ lệ; nhận PNG / JPG / BMP |
| Kéo cùng một kênh lên sơ đồ hai lần không bị chặn; kéo thả tra theo **tên** thiết bị + tên kênh | `mapControl_DragDrop` | **Sửa:** theo id, mỗi đối tượng một lần trên một bản đồ |
| Lưu sơ đồ và hàng rào là hai lần ghi; hàng rào lỗi thì sơ đồ vẫn lưu | `MapProperty.SaveFences` | **Sửa:** một giao dịch |
| Bật / tắt đầu ra ngay trên icon: đặt thẳng `CurrentState` không đọc lại, không kiểm quyền | `ZoneIcon.miToggleOutput_Click` | Không mang sang; làm ở G1-A5 (lệnh có kết quả "Không rõ") |
| Vị trí lưu là **góc trên trái** icon chia kích thước khung lúc sửa | `MapControl.MapDetails` | Bản mới lưu **tâm**. Migrator lệch tối đa nửa icon (không biết kích thước khung cũ) — ghi cho phiếu Migrator |

**Từ VMSPro** (đã làm IO trên bản đồ): toạ độ chuẩn hoá 0..1; bản đồ cha / con có chấm trên bản đồ cha; bài học H1–H3 — **không** hiện bit thô, **không** giữ giá trị cũ khi mất kết nối,
không đọc được thì hiện "?" chứ không hiện "tắt".

**Bản đồ ngoài trời (đợt sau):** công ty đã có **ViewPro Map Server** (`D:\My Projects\Github\map_server`, `GET /raster/{style}/{z}/{x}/{y}.png`, chạy trong LAN, đã lọc chủ quyền Hoàng Sa /
Trường Sa). Đề xuất dùng nó thay OSM / MBTiles của Q-UI11 — không tự kéo ô bản đồ công cộng (điều khoản + hiển thị sai chủ quyền).

## 3. Thiết kế

### 3.1 Phân lớp

| Nơi | Nội dung |
|---|---|
| `Core/Maps/Model` | `MapDraft`, `MapItem`, `MapFence`, `MapRules`, `MapTree` (cha / con, chống vòng), `MapStates` (bảng 3.4), `MapAlarmTracker` (3.5), `ImageHeader` (đọc định dạng + kích thước từ đầu tệp, không giải mã) |
| `Core/Maps/Ports`, `UseCases` | `IMapStore`, `IMapImageStore`, `IMapObjectDirectory` (kênh, camera, site — trả `Lookup`, chưa nạp ⇒ Unknown); `MapCatalogService` kế thừa `CatalogService` (kiểm lại `map.edit`) |
| `Infrastructure/Maps` | Entity, `EfMapStore`, `EfMapImageStore`, migration `Maps` (Up + Down) |
| `Shared/CmsAlarmNext.MapView` (**project mới**, `net10.0`, không WinForms / WPF, **không tham chiếu Core** — test chặn) | `Viewport` (phóng / kéo / vừa khung), `MapScene`, `MapLayout` (dùng chung cho vẽ và bấm chọn), `HitTester`, `FenceGeometry`, `MapEditor` (máy trạng thái sửa + hoàn tác), `IconShapes` (14 icon vẽ bằng đường + `map`), `MapPainter` vẽ qua `IMapCanvas` |
| `Server/Maps` | Cầu nối giao diện, nơi lưu bộ nhớ cho `--no-db` / `--legacy-db` (**cùng luật**), nối danh mục thiết bị / camera |
| `Server.Ui` | `Data/Maps.cs`, `Maps/MapCanvas.cs` + `GdiMapCanvas.cs`, `Pages/MapPage.cs` + hộp thoại |

Ghi như Luật / Camera: trạng thái bất biến → áp luật → khác biệt → một giao dịch kèm `audit_log` → công bố. `revision` lệch hoặc commit không rõ ⇒ đọc lại. Chưa nạp ⇒ từ chối ghi.

### 3.2 Bộ vẽ — đã đo, thay spike SkiaSharp / Mapsui

**Đề xuất: GDI+ qua `IMapCanvas`, không thêm gói NuGet.** WPF sau này chỉ viết thêm một lớp `IMapCanvas` trên `DrawingContext`; hình học, bấm chọn, sửa, luật màu dùng chung.

Đo trên máy dev (bitmap bộ nhớ 1920 × 1080, ảnh nền 4000 × 3000, 1 000 biểu tượng có nhãn + 50 hàng rào 20 điểm, trung vị / p95):

| | Vừa khung | 100 % | 250 % |
|---|---|---|---|
| Cả khung, nền đã đệm sẵn | 12,8 / 13,4 ms | 13,4 / 15,6 ms | 4,7 / 5,9 ms |
| Cả khung lúc đang kéo (nền vẽ nhanh) | 14,3 / 22,4 ms | 12,8 / 16,0 ms | 6,1 / 8,0 ms |

- Đạt tiêu chí 1 000 biểu tượng của GD-05. Hai điều kiện bắt buộc: nhãn **vẽ sẵn thành ảnh** (14,1 → 5,7 ms) và nền **đệm sẵn** (co ảnh chất lượng cao mất 53 ms, chỉ làm khi dừng tay 150 ms).
- Nhấp nháy chỉ vẽ lại vùng đang nháy.
- **MAP-03 đo lại, đạt:** cửa sổ thật 1080p đứng yên 20–23 ms, đang kéo 23–25 ms, một nhịp nháy 4–14 ms; bộ nhớ 4K / 150 % đứng yên 35–41 ms, đang kéo ≈ 41 ms (bảng ở phiếu) ⇒ giữ GDI+. Nền mịn co Bilinear từ
  mức 1/2, 1/4 dựng sẵn ở luồng nền, thay co chất lượng cao; nháy theo vùng thật (`GetUpdateRgn`), không theo hình bao. Màn hình 4K và DPI 150 % **thật** chưa có để đo.

### 3.3 Dữ liệu — migration `Maps`

| Bảng | Nội dung |
|---|---|
| `maps` | Tên, site (null = chung toàn hệ thống), bản đồ cha, thứ tự, ghi chú, ảnh nền, `kind` (đợt này chỉ `floor`), `revision`. Tên duy nhất trong cùng site + cha, không phân biệt hoa / thường |
| `map_images` | SHA-256, định dạng, rộng, cao, số byte, dữ liệu `bytea`. Ảnh bất biến: đổi ảnh nền = dòng mới, xoá dòng cũ cùng giao dịch |
| `map_items` | Bản đồ, loại (`DI` / `DO` / `CAM` / `MAP`), tham chiếu, tâm x / y 0..1, icon, cỡ icon, lệch nhãn, cỡ nhãn, ẩn nhãn; riêng `DI`: mảng điểm hàng rào + độ dày + lệch nhãn hàng rào |
| `map_icons` | Icon PNG tự thêm (≤ 128 px), dùng chung mọi bản đồ |

- Mỗi đối tượng **tối đa một mục trên một bản đồ** (một unique NULLS NOT DISTINCT cho mọi loại — MAP-02); được đặt trên nhiều bản đồ. Hàng rào nằm trong mục DI nên "ẩn biểu tượng khi có hàng rào" đúng sẵn.
- Khoá ngoại: kênh **CASCADE** (xoá kênh ⇒ mất mục), camera **RESTRICT** (chỉ xoá mềm), site **RESTRICT**, bản đồ đích của liên kết **CASCADE**, bản đồ cha **RESTRICT**, icon tự thêm **RESTRICT**.
- Thiết bị / camera xoá mềm ⇒ mục còn, ẩn khi xem, khi sửa hiện "đã xoá"; khôi phục thì hiện lại.
- Một lần lưu = **cả bản đồ** (thuộc tính + mọi mục) theo `revision` của bản đồ; CSDL chỉ ghi lại mục khi có đổi mục (MAP-02). Vòng cha / con chặn ở `MapTree`, mọi đường đổi cha đi qua một hàm.
- Nạp danh mục **không** đọc cột dữ liệu ảnh (test kiểm câu SQL). Ảnh tải riêng khi mở bản đồ, chạy nền, huỷ khi chuyển bản đồ.
- Giới hạn ảnh: PNG / JPG / BMP, ≤ 20 MB, ≤ 40 megapixel. `ImageHeader` kiểm trước khi lưu; giao diện giải mã thử trước khi gửi. Thay ảnh khác tỉ lệ ⇒ cảnh báo biểu tượng có thể lệch.
- Xoá bản đồ là xoá hẳn như CMS cũ (hỏi trước, nêu số mục và số liên kết trỏ tới, ghi nhật ký); còn bản đồ con thì chặn. Liên kết server (ADR 0008): cần tombstone khi làm LK.
- Site còn bản đồ ⇒ không xoá được (`SiteNotEmpty`, cả CSDL và `--no-db`).

### 3.4 Trạng thái (một hàm thuần, xét theo thứ tự)

| # | Đầu vào | Hiện |
|---|---|---|
| 1 | Danh mục chưa nạp | "?" — Chưa đọc được (**không** ẩn) |
| 2 | Kênh không còn, thiết bị đã xoá | Ẩn khi xem; "đã xoá" khi sửa |
| 3 | Thiết bị tắt | Xám — Đã tắt |
| 4 | Đang bỏ qua (có nguồn từ G1-A5) | Xám — Bỏ qua |
| 5 | Báo động đang giữ | Đỏ **nhấp nháy** — thắng cả mất kết nối (KB-52), chưa rõ và **chưa đọc được danh mục** (dòng 1): báo động không được nấp sau dấu "?" (MAP-01) |
| 6 | Thiết bị mất kết nối | Xám, nét đứt |
| 7 | Kết nối chưa rõ, hoặc chưa có giá trị | "?" xám xanh — **không** suy từ giá trị cũ |
| 8 | Khác mức bình thường theo NO / NC | Đỏ đứng — Đang kích hoạt |
| 9 | Còn lại | Xanh |

- Đầu ra: Bật (cam) / Tắt (xám viền); camera: theo `CameraStatus` (CAM-06). Mất kết nối, Chưa rõ, Đã tắt cùng cách hiện trên.
- Không chỉ dựa vào màu: nét đứt = mất kết nối, "?" = chưa rõ, "!" = kích hoạt / báo động, gạch chéo = đã tắt.
- Quy đổi NO / NC (mức 1 khác 0) đặt **một hàm** ở Core, G1-I1 dùng lại — không để bản đồ và bộ luật hiểu khác nhau. Chiều NO / NC theo mã CMS cũ, **chưa kiểm trên thiết bị** (như LCB mục 2).
- Liên kết bản đồ con: trạng thái xấu nhất của bản đồ đích và các bản đồ con của nó (Báo động > Kích hoạt > Mất kết nối > Chưa rõ > Bình thường), kèm số mục bất thường.
- Chạy CSDL hiện nay **mọi đầu vào / đầu ra là Chưa rõ** (chưa có Device Gateway) — đúng thực tế, không phải lỗi; trang có dòng ghi rõ.

### 3.5 Báo động trên bản đồ

- Cổng `IMapAlarmSource`: lõi sau này đưa `RuleDecision` vào; `MapAlarmTracker` (thuần) giữ danh sách. Chỉ luật **chạy** và có tích **Nhấp nháy và nhảy tới bản đồ** mới tạo tín hiệu.
- Giữ nhấp nháy N giây kể cả khi đầu vào đã về bình thường (KB-50), tính theo đồng hồ đơn điệu (chỉnh giờ máy không làm kẹt hay mất báo động); báo lại trong lúc giữ thì tính lại từ đầu. DISARM xoá giữ (KB-51, mục 6 B2). ARM không rõ ⇒ vẫn nháy, nhãn "ARM không rõ".
- **Nhảy:** tới bản đồ sâu nhất có đầu vào (cùng mức: theo tên), đưa mục vào giữa khung. Báo động ưu tiên thấp hơn cái đang xem, hoặc **đang sửa bản đồ** ⇒ không nhảy, chỉ vào dải báo động.
  Chỉ báo động **mới** hoặc vừa tăng ưu tiên mới nhảy: đầu vào nảy liên tục không được kéo màn hình qua lại (MAP-01; CMS cũ lần nào cũng nhảy).
- **Dải báo động** đầu trang: mọi báo động đang giữ, ưu tiên cao trước, bấm là tới. Đầu vào chưa đặt lên bản đồ nào ⇒ vẫn hiện ở dải, ghi "chưa có trên bản đồ" (không im lặng).
- Đang ở trang khác: **không** tự chuyển trang đợt này (tránh giật hộp thoại đang mở); thẻ / menu báo số để khi làm Q-UI8.
- Thử ở `--no-db`: chuột phải đầu vào → "Thử báo động (dữ liệu mẫu)". Không tự phát báo động giả theo giờ. Có CSDL thì không có lệnh này.

### 3.6 Giao diện

```
 Bản đồ, giám sát                                                          [Tự chuyển khi báo động ✓]  [Sửa bản đồ]
 ▲ 2 báo động:  Kho 1 / DI0 · Cửa chính (3)    Cổng B / DI4 · Hàng rào 4 (2)                                       ← MAP-06: luôn hiện (phiếu, yêu cầu 1)
 ┌ Tìm bản đồ… ──────┐ ┌ Toà A › Tầng 1 ──────────────────────────────── [−] 100% [+] [Vừa khung] [Nhãn ✓] ┐
 │ (Chung)           │ │                                                                                   │
 │   Tổng thể     ●2 │ │        ◉ Cửa chính          ┄┄┄┄ Hàng rào 4 ┄┄┄┄                                  │
 │ Trụ sở            │ │                                                                                   │
 │   Toà A           │ │   ▣ Cam sảnh        ? DI3 Kho lạnh                  [↘ Tầng 2  ●1]                │
 │     Tầng 1     ●1 │ │                                                                                   │
 │     Tầng 2        │ │                                                                                   │
 └───────────────────┘ └───────────────────────────────────────────────────────────────────────────────────┘
 24 mục · 1 báo động · 2 kích hoạt · 1 mất kết nối · 3 chưa rõ
```

- **Xem** (không cần đăng nhập): lăn chuột phóng theo con trỏ, kéo nền để dời, đúp vào liên kết để vào bản đồ con, đường dẫn để lên. Rê chuột: tên, trạng thái, lần đổi cuối. Bấm: khung thông tin
  (thiết bị, kênh, site, trạng thái, số luật) + "Mở trang Thiết bị / Camera / Luật".
- **Sửa** (đăng nhập, `map.edit`) ngay trên bản đồ, khung phải hai tab: **Chưa đặt lên bản đồ** (DI / DO / camera / bản đồ; lọc site, tìm, chọn nhiều, kéo thả hoặc "Đặt các mục đã chọn" theo lưới) và
  **Thuộc tính** (icon, cỡ, nhãn, hàng rào). Kéo, chọn nhiều (khung / Ctrl), phím mũi tên, Delete gỡ khỏi bản đồ, Ctrl+Z / Ctrl+Y, căn hàng.
- **Hàng rào**: chọn DI → Vẽ hàng rào; nhấp thêm điểm, đúp / Enter xong, chuột phải bỏ điểm cuối, Esc huỷ (như CMS cũ).
- **Lưu / Huỷ**: Huỷ, đổi bản đồ, rời trang khi còn thay đổi ⇒ hỏi. Phiên hết hạn khi bấm Lưu ⇒ đăng nhập lại, **không mất thay đổi**. Bản đồ vừa bị sửa ở nơi khác ⇒ báo, cho tải lại hoặc ở lại xem,
  không ghi đè im lặng.
- **Quản lý bản đồ**: thêm / sửa (tên, site, cha, ảnh, ghi chú) / xoá / đổi thứ tự. Thư viện icon: thêm, xoá icon PNG (đang dùng thì nêu số chỗ; xoá rồi về icon mặc định).
- **Cần xem lại** (chỉ khi sửa): mục trỏ đối tượng đã xoá; hàng rào mà không luật nào tích nhấp nháy bản đồ; bản đồ không có ảnh.
- Hộp xoá thiết bị / kênh / camera nêu **số mục bản đồ thật** (`DeleteImpact.MapItems` đang cứng 0); chưa nạp ⇒ "?". Không chặn xoá (mất biểu tượng không làm mất bảo vệ như mất luật).
- Dùng lại `UiGrid`, `FormGrid`, `TabHeader`, `SitePicker`, `UiIcons`, `UiMenus`, `DeviceDialogBase`. Sở thích (`UiPreferences.Map`): bản đồ mở gần nhất, tự chuyển, hiện nhãn, thời gian giữ.

## 4. Các bước

| Phiếu | Nội dung | Tệp có sẵn phải sửa | Ước lượng |
|---|---|---|---|
| **MAP-01** | Core: model, luật, cây, trạng thái, bộ giữ báo động, `MapCatalogService`, `ImageHeader` | — | 14 tệp, 1 500 dòng |
| **MAP-02** | Migration `Maps`, hai nơi lưu, test PostgreSQL | `CmsDbContext` + snapshot, `DatabaseTests` | 9 tệp, 1 000 dòng |
| **MAP-03** | Project `MapView` + `GdiMapCanvas`, `MapCanvas`; **đo lại trên màn hình, 4K, DPI 150 %** | `CmsAlarmNext.sln`, csproj Ui | 14 tệp, 1 900 dòng |
| **MAP-04** | Trang xem: cây, khung vẽ, trạng thái, thông tin, quản lý bản đồ + ảnh nền, dữ liệu mẫu. **Dừng cho chủ dự án F5** | `PageCatalog`, `UiServices`, `UiOperation`, `UiPreferences`, `DemoEnvironment`, `Program`, resx, `Demo/README.md` | 14 tệp, 2 200 dòng |
| **MAP-05** | Trang sửa: đặt mục, thuộc tính, nhãn, hàng rào, thư viện icon, hoàn tác, lưu. **Dừng cho chủ dự án F5** | resx | 11 tệp, 2 400 dòng |
| **MAP-06** | Báo động: dải, nhảy, nhấp nháy, lệnh thử; số mục ở hộp xoá; xoá kênh ⇒ đọc lại; hồ sơ review; tài liệu mục 7 | `DemoDeviceCatalog`, `Devices.cs`, `DeviceDialogs`, `CamerasPage` / `CameraDialogs`, resx | 12 tệp, 1 300 dòng |

- LCB-05 đã commit `72f3799` (hết vướng). **Vướng mới (2026-11-25):** ba phiếu bố cục của Codex chưa commit (`tasks/2026-11-25-{mainform,devices,cameras}-layout.md`; Claude kiểm: camera Đạt, hai phiếu kia Cần sửa) đang sửa `Strings*.resx`, `MainForm*`,
  `OverviewPage`, `DevicesPage`, `CamerasPage`, `InfoCard` — trùng MAP-04 (resx) và MAP-06 (`CamerasPage`, resx) ⇒ 04b bắt đầu sau khi ba phiếu đó commit — **đã commit `3485ada`** (2026-11-25); bản sửa D1 / D2 của Claude ở `DevicesPage` không chạm tệp của 04b.
  MAP-01…MAP-03 không chạm tệp nào của chúng.
- Mỗi phiếu tự build + test xanh, ghi Kết quả; không commit khi chưa được yêu cầu. Từ MAP-02 CSDL dev phải **Cập nhật lược đồ**.

## 5. Kiểm chứng

- `dotnet build CmsAlarmNext.sln` 0 cảnh báo, `dotnet test CmsAlarmNext.sln`, dùng `--artifacts-path` thư mục tạm (bản đang chạy khoá `bin`).
- **Core:** đủ 9 dòng bảng 3.4 (gồm Chưa rõ ≠ mất kết nối ≠ bình thường, báo động thắng mất kết nối, không dùng giá trị cũ); NO / NC hai chiều; KB-50, 51, 52 theo mã; giữ tính lại từ đầu; DISARM; chọn bản đồ để
  nhảy; vòng cha / con; trùng tên, trùng mục; `revision` lệch; thiếu quyền; chưa nạp; ảnh sai định dạng / quá cỡ / đầu tệp giả.
- **MapView:** toạ độ sau phóng / kéo, bấm chọn (nhãn > biểu tượng > đỉnh > đường), thêm / bớt đỉnh, hoàn tác về đúng trạng thái đầu, DPI 100 / 150 %; vẽ 1 000 biểu tượng trong ngưỡng.
- **CSDL:** `cmsnext_test_a` bị xoá sạch ⇒ **hỏi trước khi chạy** — CASCADE khi xoá kênh, RESTRICT, unique từng loại, Down / Up, hai nơi sửa một bản đồ, câu nạp danh mục không chứa cột ảnh, ảnh 20 MB.
- **Ui:** dựng trang VI / EN không khoá thô; huỷ sửa, hết phiên khi lưu; không rò `Bitmap` khi chuyển bản đồ 200 lần; ảnh harness.
- **Phá thử** từng phiếu: sửa hỏng điều kiện chính, test phải đỏ.
- **Chủ dự án F5:** cập nhật lược đồ, sơ đồ thật, kéo thả, vẽ hàng rào, thử báo động, xoá kênh đang có trên bản đồ, DPI của máy thật.
- **Không kiểm được đợt này:** trạng thái ADAM thật, báo động thật, độ trễ, nhiều máy trạm, sơ đồ chuyển từ CMS cũ.

## 6. Chủ dự án chốt 2026-11-25 — cả 5 theo đề xuất

| # | Vấn đề | Đã chốt |
|---|---|---|
| B1 | Vai trò: `Cau-truc-du-an` mục 4 để Maps trong **[5] Media**, là vai trò **tắt được** khi không có camera ⇒ khách chỉ có cảm biến mất luôn bản đồ | Chuyển Maps sang **[1] Directory** (luôn bật) |
| B2 | Nhấp nháy theo **luật có tích** (LCB) — khác KB-50: CMS cũ mọi hàng rào báo lúc ARM đều nháy, kể cả không có luật. Và DISARM | Theo luật có tích; khi sửa bản đồ hiện "Cần xem lại" nếu hàng rào chưa có luật nào tích. DISARM xoá giữ của luật **Khi ARM**; luật **Luôn báo** (nút khẩn) giữ tới hết giờ |
| B3 | Thời gian giữ nhấp nháy | Một số, theo máy như CMS cũ: 60 s, cho chỉnh 5–3600 |
| B4 | Bộ vẽ | GDI+ tự viết qua `IMapCanvas`, **không** SkiaSharp / Mapsui (số đo 3.2) |
| B5 | Bản đồ ngoài trời đợt sau | ViewPro Map Server của công ty, thay Q-UI11 |

## 7. Tài liệu sửa khi duyệt

`Ke-hoach-giao-dien-server.md` (mục 7 trỏ sang tệp này, GD-05, Q-UI11) · `Cau-truc-du-an-cms-alarm-next.md` (mục 4: Maps; thêm `Shared/CmsAlarmNext.MapView`) ·
`Lo-trinh-trien-khai.md` (GĐ2 dòng sơ đồ) · `Kich-ban-nghiep-vu-ban-cu.md` (KB-31, 50, 51; Q-D4) · `docs/README.md`.

## 8. Rủi ro

- Số đo bộ vẽ: MAP-03 đã đo cửa sổ thật 1080p; màn hình 4K thật chưa có để đo (bộ nhớ 4K / 150 %: 35–41 ms mỗi khung) ⇒ kiểm ở lần F5 trên máy có màn hình đó.
- `ReaLTaiizor` tô lại nền control (đã gặp ở GD-01) ⇒ `MapCanvas` tự vẽ toàn bộ, không dựa vào `BackColor`.
- Ảnh nền lớn: 40 megapixel ≈ 160 MB khi giải mã ⇒ chỉ giữ ảnh của bản đồ đang mở và một ảnh gần nhất.
- Sao lưu CSDL to thêm theo ảnh; dọn ảnh mồ côi phải cùng giao dịch, không để tiến trình nền đoán.
- Trang sửa là phần nặng nhất (MAP-05) và dễ phát sinh góp ý thao tác ⇒ chốt bố cục ở lần F5 của MAP-04 trước.
