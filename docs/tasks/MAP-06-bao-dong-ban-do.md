# MAP-06 — Trang Bản đồ: báo động (dải, tự chuyển, nhấp nháy, lệnh thử), số mục bản đồ ở hộp xoá — 2026-12-05

Trạng thái: **Xong mã 2026-12-05, commit `99e92df`** — chờ chủ dự án xem F5 và Codex review (giao "Bắt đầu MAP-06" 2026-12-05, kế hoạch `Ke-hoach-ban-do-gis.md` đã duyệt)
Loại: Giao diện + lớp nối (thay đổi nhỏ ở Core: `MapStateView.Alarms`, `MapTree.FindDeepest` có lọc)
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-ban-do.md` mục 3.5 (báo động), 3.6 (giao diện, hộp xoá), 6 (B2, B3); `docs/Ke-hoach-ban-do-gis.md` mục 5; phiếu MAP-04, MAP-05.

## Bối cảnh
MAP-01 có lõi báo động thuần: `MapAlarmState` (giữ theo đồng hồ đơn điệu, DISARM, hết giờ), `MapJump.Choose`, `MapAlarmBoard`, `MapTree.FindDeepest`. MAP-04 / MAP-05 có trang xem / sửa;
khung vẽ đã nhấp nháy mục báo động. Chưa có: dải báo động, tự chuyển, chỉnh thời gian giữ, cách thử khi chưa có luồng sự kiện thật (G1-A4), số mục bản đồ thật ở hộp xoá
(`DemoDeviceCatalog.PreviewDelete` đang đếm tạm "thiết bị có site"), đọc lại bản đồ sau khi xoá kênh (CSDL đã CASCADE mục bản đồ, bộ nhớ chưa biết). Không ai gọi `MapAlarmBoard.Disarm`.

## Yêu cầu / tiêu chí nghiệm thu
1. **Dải báo động** dưới đầu trang, một dòng: "N báo động:" + các báo động đang giữ (ưu tiên cao trước, rồi mới nhất — thứ tự của lõi), mỗi mục "thiết bị / kênh (ưu tiên)";
   tooltip: ưu tiên, lần báo cuối, bản đồ sẽ mở, "ARM không rõ" nếu có. Không đủ chỗ ⇒ "+N khác" mở danh sách đủ. Đầu vào chưa đặt lên bản đồ nào ⇒ vẫn hiện, ghi
   "chưa có trên bản đồ" (bấm không làm gì). Không có báo động ⇒ "Không có báo động".
   Lệch kế hoạch 3.6 ("chỉ hiện khi có"): dòng luôn hiện — chứa hai tuỳ chọn ở mục 3, và khung vẽ không bị co / giãn mỗi khi báo động đến / hết.
2. **Bấm một báo động** ⇒ mở bản đồ sâu nhất có đầu vào đó (ưu tiên bản đồ thuộc site đang làm việc), đưa mục vào giữa khung (ảnh nền đang tải ⇒ đưa vào giữa khi tải xong).
   Đang sửa ⇒ hỏi như đổi bản đồ.
3. **Tuỳ chọn** ở cuối dải, nhớ trong sở thích máy (`MapPagePreferences`): "Tự chuyển khi báo động" (mặc định bật), "Giữ nhấp nháy [60] giây" (5–3600, áp cho bảng báo động của tiến trình).
4. **Tự chuyển** theo `MapJump.Choose`: chỉ báo động mới hoặc vừa tăng ưu tiên; không nhường cho ưu tiên thấp hơn cái đang xem; không chuyển khi đang sửa hoặc đã tắt tuỳ chọn;
   chỉ tới bản đồ thuộc site đang làm việc (bản đồ chung luôn được); báo động có sẵn lúc mở trang không kéo màn hình (chỉ ở dải). Tự chuyển không ghi "bản đồ mở gần nhất".
   Đang ở trang khác ⇒ không tự chuyển trang (kế hoạch 3.5).
5. **Nhấp nháy**: giữ như MAP-04 (khung vẽ, số trên cây); trạng thái đọc từ cùng một ảnh chụp với dải (`MapStateView.Alarms`).
6. **Lệnh thử** (chỉ dữ liệu mẫu — nơi lưu bản đồ trong bộ nhớ): chuột phải một đầu vào trên bản đồ (chế độ xem) → "Thử báo động (dữ liệu mẫu)". Tín hiệu: ưu tiên cao nhất trong
   các luật đang bật có tích nhấp nháy của đầu vào (không có ⇒ 2), "Luôn báo" nếu một luật như vậy là Luôn báo, site của kênh. Có CSDL ⇒ không có lệnh. Không tự phát theo giờ.
7. **DISARM** một site qua Server UI ⇒ bỏ giữ nhấp nháy của luật Khi ARM thuộc site đó (KB-51, B2); Luôn báo giữ tới hết giờ.
8. **Hộp xoá** nêu số mục bản đồ thật, chưa nạp danh mục bản đồ ⇒ "?"; không chặn xoá:
   thiết bị (biểu tượng của mọi kênh thuộc thiết bị), kênh ("N mục trên bản đồ bị gỡ theo"), camera ("N biểu tượng trên bản đồ sẽ cần xem lại").
9. **Xoá kênh ⇒ đọc lại danh mục bản đồ**: CSDL đã CASCADE; bộ nhớ (dữ liệu mẫu) tự gỡ mục như CASCADE (không tăng `revision`, giống CSDL). Đọc lại lỗi ⇒ báo, nạp lại ở nền.
10. VI + EN đủ khoá; không chữ cứng.

## Được sửa — CHỈ các tệp này
- Mới: `src/Server/CmsAlarmNext.Server.Ui/Pages/MapAlarmBar.cs`, `src/Server/CmsAlarmNext.Server/Devices/IDeviceMapUsage.cs`,
  `tests/CmsAlarmNext.Server.Ui.Tests/MapAlarmPageTests.cs`, `docs/reviews/2026-12-05-map06/{scope,ledger}.md`
- Core: `src/Server/CmsAlarmNext.Core/Maps/UseCases/MapStateView.cs` (thêm `Alarms`), `Maps/Model/MapTree.cs` (`FindDeepest` lọc theo site),
  `tests/CmsAlarmNext.Core.Tests/{MapAlarmTests,MapRulesTests}.cs`
- Server.Ui: `Data/Maps.cs`, `Data/Devices.cs`, `Pages/MapPage.cs`, `Pages/DeviceDialogs.cs`, `Pages/CameraDialogs.cs`, `Pages/CamerasPage.cs`, `Resources/Strings.resx`, `Resources/Strings.en-US.resx`
- Server: `Maps/MapCatalog.cs`, `Maps/MapCatalogs.cs`, `Maps/MemoryMapStore.cs`, `Demo/DemoDeviceCatalog.cs`, `Demo/DemoEnvironment.cs`, `EventAlarm/ArmControl.cs`, `Legacy/LegacyDeviceCatalog.cs`
- Test có sẵn (theo chữ ký mới): `MapPageTests.cs`, `MapCatalogsTests.cs`, `AlarmCatalogsTests.cs`, `CamerasPageTests.cs`, `ChannelManagementTests.cs`, `DemoDeviceCatalogTests.cs`,
  `DevicesPageTests.cs`, `UiIconsTests.cs`
- Tài liệu: phiếu này, `docs/Ke-hoach-ban-do.md` (trạng thái), tài liệu mục 7 kế hoạch bản đồ nếu còn lệch, `tiendotrienkhai.md`.

## Không được
- Sửa `MainForm`, `MapCanvas`, `MapView`, Infrastructure; thêm gói NuGet; phát báo động giả theo giờ; tự chuyển trang; commit khi chưa yêu cầu; push.

## Bẫy liên quan
- `MapAlarmBoard` dùng đồng hồ đơn điệu; giao diện không tự tính hết giờ.
- `IDeviceMapUsage` được gọi **trong khoá** danh mục thiết bị (như `IDeviceRuleUsage`): chỉ đọc ảnh chụp, không lấy khoá, không gọi ngược.
- Mở bản đồ có ảnh chưa tải ⇒ cảnh rỗng, `CenterOn` trả false ⇒ phải đưa vào giữa sau khi tải xong.
- Dựng lại control con nhiều lần (mục trong dải): huỷ đúng control cũ, không `SetToolTip` dồn cho control đã huỷ (lỗi D1 trang Thiết bị).
- Đặt `Visible` / đổi kiểu nút dồn dập lúc chuyển bản đồ làm GDI+ báo lỗi (MAP-05) — chỉ đổi khi giá trị khác.
- Chạy CSDL: đầu vào Chưa rõ là đúng, không phải lỗi; lệnh thử không có.

## Tự kiểm
- `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test CmsAlarmNext.sln` (`--artifacts-path` thư mục tạm); phá thử điều kiện chính; ảnh harness VI / EN (cửa sổ riêng, không chụp màn hình).
  Không chạy app thật. Dừng cho chủ dự án F5.

## Kết quả — người triển khai ghi

Claude, 2026-12-05, nhánh `main`, commit `99e92df` (chủ dự án yêu cầu commit 2026-12-05; kế hoạch GIS commit riêng `a72fce6`).

**Đã làm theo yêu cầu 1–10:**
- `MapAlarmBar` (mới): dòng "N báo động:" / "Không có báo động"; mục dùng lại (LinkLabel), "+N khác" mở menu đủ danh sách; mục chưa có trên bản đồ không bấm được;
  "Tự chuyển khi báo động" + "Giữ nhấp nháy [60] giây" — ô giữ chỉ áp khi rời ô / Enter (gõ "120" đi qua "12", áp 12 s sẽ bỏ hẳn báo động đã giữ lâu hơn).
- `MapPage`: dải đọc từ cùng ảnh chụp `MapStateView.Alarms` với khung vẽ; tự chuyển theo `MapJump.Choose` (không lần đọc đầu, không khi đang sửa / đã tắt, chỉ bản đồ của site
  đang làm việc hoặc bản đồ chung); bấm ở dải mở bản đồ sâu nhất ở mọi phạm vi (ưu tiên site đang làm việc), ghi "bản đồ mở gần nhất"; ảnh nền đang tải ⇒ đưa vào giữa khi tải xong;
  chuột phải đầu vào (chế độ xem, dữ liệu mẫu) → "Thử báo động (dữ liệu mẫu)".
- Core: `MapStateView.Alarms` (danh sách theo thứ tự lõi), `MapTree.FindDeepest(item, where)`.
- `MapCatalogs.RaiseTest`: ưu tiên = cao nhất của luật đang bật có tích nhấp nháy (không có ⇒ 2), Luôn báo nếu một luật như vậy là Luôn báo, site của kênh; kênh không còn ⇒ không phát.
- `ArmControl`: DISARM thành công ⇒ `MapAlarmBoard.Disarm(site)`; lệnh bị từ chối không bỏ gì.
- Hộp xoá: `DeleteImpact.MapItems` / `ChannelDeleteImpact.MapItems` (null = "?") qua `IDeviceMapUsage` (gọi trong khoá danh mục thiết bị, chỉ đọc ảnh chụp); camera đếm qua `IMapCatalog.CountItems`.
- Xoá kênh: `MapCatalogs.OnChannelsDeletedAsync` — dữ liệu mẫu gỡ mục như CASCADE (`MemoryMapStore.RemoveObjects`, không tăng `revision`), rồi đọc lại; lỗi ⇒ báo + nạp lại ở nền.
  Chạy CSDL đi cùng đường (`DemoDeviceCatalog` có `MapUsage` ở mọi chế độ trừ `--legacy-db`), chỉ không gỡ trong bộ nhớ.
- resx VI / EN: 17 khoá mới (`Map_Alarm*`, `Map_AutoJump*`, `Map_Hold*`, `Map_TestAlarm`, `ChanDel_MapItems`, `Cam_DeleteMap*`).
- Tài liệu mục 7 kế hoạch bản đồ (còn lệch từ MAP-01): `Ke-hoach-giao-dien-server.md` (mục 7 trỏ sang kế hoạch bản đồ, Q-UI11 đã chốt), `Cau-truc-du-an-cms-alarm-next.md`
  (Maps sang [1] Directory, thêm `Shared/CmsAlarmNext.MapView`), `Lo-trinh-trien-khai.md` (GĐ2 dòng sơ đồ), `Kich-ban-nghiep-vu-ban-cu.md` (KB-31, 50, 51, Q-D4), `README.md`;
  `Ke-hoach-ban-do.md` (trạng thái, 3.6 dải luôn hiện). Hồ sơ review `docs/reviews/2026-12-05-map06/`.

**Lệch mục "Được sửa":** test `MapStateView.Alarms` ở `MapStatesTests.cs` (chỗ có sẵn test của `MapStateView`), không ở `MapAlarmTests.cs`; `MapCatalogsTests.cs`, `UiIconsTests.cs` không cần đổi.

**Tự kiểm:**
- `dotnet build CmsAlarmNext.sln --artifacts-path <tạm>`: 0 cảnh báo, 0 lỗi.
- `dotnet test CmsAlarmNext.sln`: MapView 78, Core 599 (+1), Desktop.Presentation 117, Infrastructure 285, DeviceGateway 63, Server.Ui 741 (+16 — `MapAlarmPageTests`) — đạt hết
  (test PostgreSQL bỏ qua như cũ khi không có biến môi trường).
- Phá thử 8 điều kiện, mỗi lần `MapAlarmPageTests` đỏ: bỏ chặn lần đọc đầu; bỏ "đang sửa"; tự chuyển ra ngoài site; bỏ gọi DISARM; bỏ gỡ mục khi xoá kênh;
  đếm thiết bị kiểu cũ; mục "chưa có trên bản đồ" bấm được; bỏ đưa vào giữa sau khi tải ảnh.
- Ảnh harness (`DrawToBitmap` cửa sổ ngoài màn hình, `CMS_UI_PREVIEW_DIR`): trang Bản đồ có 4 báo động VI 1280 px (1 mục + "+3 khác") / EN 1920 px (đủ 4 mục);
  hộp xoá kênh (số / "?"), hộp xoá camera — VI và EN.
- Tệp sửa giữ CRLF; resx giữ BOM. `build.ps1 -ChecksOnly`: chưa có `build.ps1` trong repo (G0-B) — khớp khoá VI / EN do test resx trong bộ Server.Ui kiểm.

**Chưa kiểm / giới hạn:**
- Cửa sổ thật (F5), DPI 150 % / 4K, nhấp nháy khi khung vẽ đang hiện (test kiểm kiểu nhấp nháy của mục, bộ đếm nhịp chỉ chạy khi hiện).
- Chế độ CSDL: số mục ở hộp xoá và CASCADE + đọc lại sau khi xoá kênh chưa chạy với PostgreSQL (test tích hợp do chủ dự án chạy).
- Báo động thật: chưa có luồng sự kiện → luật → bản đồ (G1-A4); hiện chỉ lệnh thử ở dữ liệu mẫu.
- Gặp khi chụp, **ngoài phạm vi** (đầu trang không đổi): ở 1280 px tiếng Việt chữ "Bản đồ, giám sát" xuống hai dòng vì hàng nút dài.
