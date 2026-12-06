# GIS-05 — Client WPF: bản đồ GIS trong tab Bản đồ trực ban

Trạng thái: **05a đã commit** (chủ dự án xem F5 2026-12-06; chờ Codex review); **05b đã commit** (chờ Codex review)
Loại: Client WPF + gói ngoài
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`; `docs/Ke-hoach-ban-do-gis.md` mục 4.1, 4.3, 4.5, 4.6, 5; phiếu `GIS-03-server-ui-gis.md` (cách Server UI làm: gom cụm, nhảy, ô nền, bẫy GMap),
`GIS-04-muc-site.md`, `TB-09-mat-ve-wpf.md`, `TB-10-ban-do-truc-ban.md`.

## Bối cảnh
TB-10 có tab Bản đồ trực ban cho mặt bằng; bản đồ GIS hiện lời báo "chưa hiển thị được". Server UI đã có GIS (GIS-03, phương án B: không dùng `GMapControl`).

Chủ dự án chốt 2026-12-06:
- Client làm **theo kế hoạch gốc**: gói `GMap.NET.WinPresentation`, **lớp con `GMapControl`** (GMap vẽ ô nền, dời / phóng), mục vẽ bằng mặt vẽ WPF của TB-09 —
  khác Server UI (phương án B).
- **Tách 05a / 05b**, dừng cho chủ dự án xem F5 giữa hai phần. "Nút vị trí ba trạng thái" chưa rõ nghiệp vụ ⇒ chưa làm (như GIS-03).

## Phương án — 05a (xem GIS)
1. **Gói**: `GMap.NET.WinPresentation` 2.1.7 (cùng bản `GMap.NET.Core` đã ghim) + tham chiếu trực tiếp `System.Data.SqlClient` 4.9.1 (bản 4.8.3 kéo theo có lỗ hổng) —
   chỉ ở `Desktop`. Presentation / Sdk / MapView không tham chiếu GMap.
2. **Hợp đồng** (`Client.Sdk`): `MapDto.Geo` (`MapGeoViewDto`: vĩ độ, kinh độ, zoom mặc định, zoom tối đa — null với mặt bằng); `MapCatalogDto.TileBaseUrl`
   (địa chỉ Map Server Server trả); `MapPointStatusDto` thêm `Badge` (mục Site: số đầu vào đang báo động) và `Arm` (mục Site). Vị trí mục GIS là toạ độ Web Mercator
   chuẩn hoá (0…1) như lõi.
3. **Dữ liệu giả**: GIS "Toàn quốc" (gốc) — mục Site cho các site mẫu (Hà Nội có vài site sát nhau để thấy gom cụm, Hải Phòng, Bắc Ninh, Hưng Yên, Đà Nẵng…),
   liên kết tới "Kho Long Biên — Tổng thể", vài đầu vào / camera đặt thẳng trên GIS; trạng thái Site gộp từ thiết bị + báo động, ARM theo `SampleWorld`.
   Địa chỉ Map Server mẫu: `Client:MapServerUrl` trong `appsettings.Development.json` (mặc định `http://localhost:15020`).
4. **Presentation**: `ClientSceneBuilder` dựng cả mục Site (huy hiệu số, ARM; "?" khi không rõ — không bao giờ coi là DISARM); tự chuyển xét cả bản đồ GIS
   (vẫn chọn bản đồ sâu nhất); ViewModel báo bản đồ GIS (khung mặc định, zoom tối đa, địa chỉ nền), mục Site bấm đúp ⇒ mở mặt bằng gốc của site.
5. **`GeoMapView : GMapControl`** (Desktop/Maps):
   - provider `vms-dark` (cùng `Id` GUID với Server UI / VMSPro), URL `<địa chỉ>/raster/vms-dark/{z}/{x}/{y}.png`; `ServerAndCache`, bộ đệm ở
     `%LocalAppData%\CMSAlarmNext\MapCache\Desktop` (không chung tệp SQLite với Server UI, không dùng thư mục `GMap.NET` của VMSPro); không có địa chỉ ⇒ không tải;
   - ô lỗi / ô tải được ⇒ `TileHealth` (5 ô lỗi liên tiếp ⇒ dải "Không tải được nền bản đồ từ <địa chỉ> — điểm và báo động vẫn hiển thị");
   - zoom nguyên 2 … zoom tối đa của bản đồ; kéo trái = dời (GMap), lăn = một mức; tâm giữ trong vùng 102–118°E, 6–24°N (nới theo tâm mặc định); "Vừa khung" = khung mặc định;
   - `OnRender`: GMap vẽ ô, rồi vẽ mục bằng `MapLayout` + `MapPainter` (khung nhìn `Viewport.Geo` lấy từ tâm / zoom của GMap); nhấp nháy 500 ms vẽ lại;
     ghi công "© OpenStreetMap contributors" góc dưới phải;
   - gom cụm khi xem (như Server UI): bấm cụm ⇒ phóng tới mức tách, hoặc xoè (zoom tối đa / cách nhau < 25 m); nhảy báo động: vào giữa, ít nhất zoom 16 hoặc mức tách,
     vẫn chung cụm thì xoè;
   - bấm / bấm đúp / chuột phải mục, rê chuột hiện tên như `FloorMapView`.
6. **Tab Bản đồ**: bản đồ GIS hiện `GeoMapView` (thay lời báo); mặt bằng giữ `FloorMapView`; cùng thanh công cụ, cùng Tự chuyển / Nhãn / phóng.
7. Test: Presentation (dựng Site, tự chuyển sang GIS, bấm đúp Site, dữ liệu mẫu GIS); Desktop (giới hạn zoom / vùng, khung nhìn khớp GMap, gom cụm, nhảy, ô lỗi ⇒ dải báo)
   — không gọi Map Server thật trong test tự động. Ảnh harness có ô thật nếu máy dev có Map Server `localhost:15020` (chỉ đọc).

## 05b (sau khi chủ dự án xem F5 05a)
Thanh vĩ / kinh độ dưới con trỏ (bấm để chép); ô tìm mục trên bản đồ đang xem; hộp Cài đặt (TB-14) thêm: kiểu nền tối / sáng, ghi đè địa chỉ Map Server của máy,
"Xoá bộ đệm nền".

Phương án (chép cách làm GIS-03b của Server UI):
1. **Tuỳ chọn máy** (`ClientPreferences`): `MapBrightTiles` (mặc định tối), `MapServerUrl` (null = địa chỉ Server trả). Địa chỉ lạ trong tệp ⇒ bỏ, báo `onError`.
   `IPreferences` thêm sự kiện `Changed` để tab Bản đồ áp ngay sau khi Lưu hộp Cài đặt.
2. **Địa chỉ nền hiệu lực** (ViewModel bản đồ): ghi đè của máy → địa chỉ Server trả (kế hoạch GIS 4.5). Kiểu nền `vms-dark` / `vms-bright`.
3. **Hộp Cài đặt**: thêm tab "Bản đồ" — kiểu nền Tối / Sáng; ô địa chỉ Map Server của máy (trống = theo Server; chỉ nhận `http(s)://…`, sai ⇒ báo dưới ô, nút Lưu tắt);
   nút "Xoá bộ đệm nền" (RAM + tệp SQLite của client — đặt đúng thư mục `MapCache\Desktop` trước khi xoá, không bao giờ xoá bộ đệm `GMap.NET` chung) báo số ô đã xoá.
   Kiểu / địa chỉ chỉ áp khi Lưu; xoá bộ đệm làm ngay.
4. **Thanh toạ độ** (góc dưới trái bản đồ GIS): "vĩ độ, kinh độ" tại con trỏ (6 chữ số); **Ctrl + bấm** trên bản đồ chép vào clipboard (như Server UI), thanh báo "Đã chép …".
5. **Ô tìm mục** trên thanh công cụ (cả mặt bằng và GIS): Enter ⇒ mục đầu tiên có tên chứa chữ gõ (không phân biệt hoa thường / dấu) vào giữa; Enter lại ⇒ mục khớp tiếp theo;
   không có ⇒ thông báo `Map_FindNone`.

Được sửa thêm (05b): `Desktop.Presentation/Preferences.cs`, `Settings/*`, `MainViewModel.cs`; `Desktop/Views/SettingsWindow.xaml(.cs)`, `App.xaml.cs`,
`Desktop/Maps/*` (bộ đệm), `Views/Operator/OperatorMapView.xaml(.cs)`, resx; test hai project client.

## Không làm
- Nút vị trí ba trạng thái (chờ nghiệp vụ). Sửa bản đồ trên client. Chuyển Server UI sang `GMapControl`.

## Được sửa — 05a
- `Directory.Packages.props` (thêm `GMap.NET.WinPresentation`), `src/Clients/CmsAlarmNext.Desktop/CmsAlarmNext.Desktop.csproj`, `appsettings.Development.json`, `App.xaml.cs`
- `src/Clients/CmsAlarmNext.Desktop/Maps/GeoMapView.cs`, `Maps/VmsTileProvider.cs` (mới), `Views/Operator/OperatorMapView.xaml(.cs)`, `Resources/Strings*.resx` (thêm khoá)
- `src/Clients/CmsAlarmNext.Client.Sdk/Contracts/MapContracts.cs`; `src/Clients/CmsAlarmNext.Client.Sdk.Fake/SampleMaps.cs`, `SampleMapApi.cs`
- `src/Clients/CmsAlarmNext.Desktop.Presentation/Operator/Maps/*`
- `tests/CmsAlarmNext.Desktop.Presentation.Tests/*`, `tests/CmsAlarmNext.Desktop.Tests/*`
- `docs/tasks/GIS-05-client-gis.md`, `tiendotrienkhai.md`

## Không được
- Sửa `CmsAlarmNext.MapView`, Core, Server UI (cần thì báo); gói khác ngoài hai gói trên; gọi Map Server thật trong test tự động; commit khi chưa được yêu cầu; push.

## Bẫy liên quan
- GIS-03 mục "Bẫy": provider GMap tự đăng ký theo `Id`, mỗi provider một thể hiện cho cả tiến trình; `GMaps.Instance` dùng chung — đặt `Mode` / bộ đệm một lần.
- `GMapControl` (WPF) mặc định kéo bằng chuột phải, zoom lẻ, có menu / phím riêng — đặt lại cho đúng cách dùng của client.
- Khung nhìn của bộ vẽ phải khớp từng điểm ảnh với ô GMap (cùng Web Mercator 256 px) — kiểm bằng test.
- Gotcha 5 (`--artifacts-path`), Gotcha 6 (CRLF). Trạng thái / ARM không rõ ⇒ "?".

## Tự kiểm
- `dotnet build CmsAlarmNext.sln --artifacts-path <tạm>` 0 cảnh báo; test Presentation, Desktop, MapView; khoá resx VI / EN đủ; ảnh harness GIS.

## Kết quả — người triển khai ghi

**05a — 2026-12-06, Claude; chủ dự án xem F5 xong, commit "GIS-05a: …" trên `main`.**

- Gói: `GMap.NET.WinPresentation` 2.1.7 + `System.Data.SqlClient` 4.9.1 (trực tiếp) — chỉ ở `Desktop`.
- Hợp đồng: `MapDto.Geo` (`MapGeoViewDto`), `MapCatalogDto.Geo` (`MapGeoSettingsDto`: địa chỉ Map Server, ghi công), `MapPointStatusDto.Badge` / `Arm`
  (`MapArmState`), `MapObjectRef.Site`. Tham số mới đều có mặc định — chỗ gọi cũ không đổi.
- Dữ liệu giả: GIS "Toàn quốc" (11 site, Hà Nội 6 site sát nhau; "Nút khẩn quầy giao dịch" của Thanh Xuân đặt thẳng trên GIS; camera Mỹ Đình); Site: trạng thái gộp
  (mặt bằng của site + kết nối thiết bị), huy hiệu = số đầu vào của site đang báo động, ARM theo `SampleWorld`. `Client:MapServerUrl` (mặc định `localhost:15020`).
- Presentation: `ClientSceneBuilder` dựng mục Site (ARM lạ / thiếu ⇒ "?"), `MapCatalogTree.SiteRootMap` (như `MapPage.SiteRootMap` của Server UI), tự chuyển xét cả GIS,
  bấm đúp Site ⇒ mặt bằng gốc của site hoặc thông báo `Map_SiteNoFloor`.
- `GeoMapView : GMapControl`: GMap chỉ vẽ ô (tắt kéo / lăn / chọn vùng / phím của GMap); khung nhìn bộ vẽ **bám điểm ảnh GMap** (`PixelAligned` — cùng phép làm
  tròn tâm của GMap); gom cụm / xoè / nhảy báo động chép từ `MapCanvas` của Server UI; nền lỗi ⇒ dải `Map_GeoTilesFailed`, cứ 15 s tải lại ô lỗi (GMap không tự hỏi lại);
  bộ đệm `%LocalAppData%\CMSAlarmNext\MapCache\Desktop`. Tab Bản đồ: GIS thay lời báo `Map_GeoLater` (bỏ khoá này).
- Bẫy gặp (ghi lại cho 05b):
  - `GMapControl` che `InvalidateVisual()` bằng bản chỉ báo luồng vẽ lại của nó (chưa chạy khi control chưa nạp, có trễ) ⇒ dùng `InvalidateVisual(true)`.
  - `float − long` trong phép bám điểm ảnh bị tính bằng float ⇒ lệch 1–2 px ở zoom ≥ 17; tính bằng double (test so `FromLatLngToLocal` của GMap, sai ≤ 0,5 px).
  - Test không cửa sổ: lần bố cục lại sau đó co view gốc về cỡ nội dung ⇒ helper `Layout` đặt cỡ cố định.
- Test: Presentation 156 (thêm 6 — `MapGeoTests`), Desktop 36 (thêm 7 — `GeoMapViewTests`, `OperatorMapViewTests` GIS). Khớp điểm ảnh GMap chạy GMap trong cửa sổ ẩn
  (`HwndSource` không `WS_VISIBLE`, nguồn ô trống — không gọi mạng). Ảnh harness có ô thật: đặt `CMS_GIS_TILE_URL=http://localhost:15020` + `CMS_UI_PREVIEW_DIR`.
- Chưa kiểm: 150 % DPI / nhiều màn hình; Map Server ở máy khác; Server thật (chưa có API bản đồ — vẫn `UnsupportedMapApi`).

**05b — 2026-12-06, Claude; commit "GIS-05b: …" trên `main` (chủ dự án cho commit trước đợt bản đồ client theo VMSPro.Client).**

- Tuỳ chọn máy `MapBrightTiles`, `MapServerUrl` (`desktop.json`; địa chỉ lạ trong tệp ⇒ bỏ + log); `IPreferences.Changed` (tab Bản đồ áp ngay sau khi Lưu).
  `MapServerAddress` (chỉ `http(s)://máy[:cổng][/đường]`, bỏ `/` cuối), `GeoText` (6 chữ số, dấu chấm — như Server UI).
- ViewModel bản đồ: `TileBaseUrl` = ghi đè của máy → địa chỉ Server; `BrightTiles`; `FindText` / `FindCommand` (`FindItem`: không phân biệt hoa thường / dấu,
  Enter lại ⇒ mục kế, đổi bản đồ ⇒ từ đầu; không có ⇒ `Map_FindNone`) — dùng cả mặt bằng và GIS.
- Hộp Cài đặt: tab **Bản đồ** (kiểu nền Tối / Sáng, địa chỉ Map Server của máy — sai thì báo + tắt Lưu, "Xoá bộ đệm nền" làm ngay + báo số ô).
  `IMapTileCache` (Presentation) ← `GeoTileCache` (Desktop) ← `GeoMapView.ClearTileCache()`: bộ đệm chính GMap giờ **đặt rõ** `SQLitePureImageCache` ở
  `MapCache\Desktop` khi khởi tạo, và chỉ xoá khi đúng thư mục đó (xoá trước khi mở GIS nào cũng không chạm bộ đệm `GMap.NET` chung).
- Tab Bản đồ: ô tìm trên thanh công cụ; thanh toạ độ góc dưới trái (GIS), **Ctrl + bấm** chép (clipboard bận ⇒ `Map_CopyFailed`).
- Resx +18 khoá VI / EN (164 / 164).
- Test: Presentation 173 (+17: `MapGeoSettingsTests`, tuỳ chọn tệp), Desktop 39 (+3: thanh toạ độ / chép / tìm / nguồn nền theo máy, xoá bộ đệm chỉ thư mục client,
  tab Bản đồ của hộp Cài đặt). `dotnet build CmsAlarmNext.sln` 0 cảnh báo. Ảnh harness `gis05b-*` (có ô thật nền sáng từ Map Server `localhost:15020`, chỉ đọc).
- Chưa kiểm: Ctrl + bấm bằng chuột thật và clipboard thật (test gọi thẳng `CopyLatLon`); xoá bộ đệm trên tệp bộ đệm đang có ô (test chạy thư mục tạm);
  150 % DPI.

## Kiểm tra — người kiểm tra ghi
