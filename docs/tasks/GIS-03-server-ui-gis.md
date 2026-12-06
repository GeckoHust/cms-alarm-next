# GIS-03 — Server UI: xem bản đồ GIS (nền ô GMap.NET) — 2026-12-05

Trạng thái: **GIS-03a xong mã 2026-12-05, đã commit** (mã commit ở tiendotrienkhai.md mục 5) — chờ chủ dự án xem F5 (`--no-db`, bản đồ "Toàn quốc"); **GIS-03b đã commit 2026-12-06** (chủ dự án xem F5 rồi yêu cầu commit; mã commit ở tiendotrienkhai.md mục 5) — chờ Codex review
Loại: Giao diện Server UI + gói ngoài
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-ban-do-gis.md` (đã duyệt 2026-12-05) mục 4.1, 4.3, 4.5; phiếu `GIS-01-loi-gis.md`, `GIS-02-luu-gis.md`.

## Bối cảnh
GIS-01 (`4889bd4`) có lõi GIS (khung nhìn, Web Mercator, gom cụm, đếm lỗi nền); GIS-02 (`a64dbff`) lưu bản đồ GIS và địa chỉ Map Server. Chủ dự án giao
"Commit rồi làm GIS-03" 2026-12-05. Phiếu lớn (ước lượng 14 tệp, 1 800 dòng) ⇒ tách hai phần, dừng cho chủ dự án xem F5 giữa hai phần.

**Lệch kế hoạch 4.1 — chủ dự án chọn 2026-12-05 (phương án B):** không làm lớp con `GMapControl`. Giữ `MapCanvas` hiện có (chuột, sửa, nháy, bấm chọn, vùng vẽ lại);
nền GIS là một lớp ô mới, lấy ô qua **`GMap.NET.Core`** (provider `vms-dark` / `vms-bright`, bộ đệm RAM + SQLite của GMap); `MapCanvas` tự dời / phóng.
Lý do: một khung vẽ cho cả mặt bằng và GIS, nhấp nháy chỉ vẽ lại vùng mục (không vẽ lại cả control GMap), không phải đồng bộ hai bộ khung nhìn.
Hệ quả: dùng gói `GMap.NET.Core` thay `GMap.NET.WinForms`; tự làm giới hạn zoom / vùng và vẽ ô ở mức lẻ.

## Yêu cầu / tiêu chí nghiệm thu — GIS-03a (xem)
1. Gói: `GMap.NET.Core` 2.1.7 + tham chiếu trực tiếp `System.Data.SqlClient` 4.9.1 (bản 4.8.3 kéo theo có lỗ hổng, build đỏ) — chỉ ở `Server.Ui`.
   Core, Infrastructure, `MapView` không tham chiếu GMap.
2. Nguồn ô (`Maps/GeoTiles.cs`):
   - provider `vms-dark` / `vms-bright`, `Id` viết dạng thuộc tính `=> new Guid(...)` (GUID như VMSPro), phép chiếu Mercator, URL `<địa chỉ>/raster/<kiểu>/{z}/{x}/{y}.png`;
   - provider chạy trên luồng nền: không ném lỗi ra ngoài; đếm ô lỗi / ô tải được vào `TileHealth` (5 ô lỗi liên tiếp ⇒ báo lỗi, 1 ô tải được ⇒ hết lỗi); địa chỉ đọc an toàn luồng;
   - `GMaps.Instance`: đặt một lần cho cả tiến trình — `Mode = ServerAndCache`, bộ đệm SQLite ở `%LocalAppData%\CMSAlarmNext\MapCache` (không dùng thư mục `GMap.NET`
     chung với VMSPro); đóng trang thì `CancelTileCaching()`;
   - tải ô không chặn luồng giao diện (tối đa vài ô cùng lúc, ô không còn cần thì bỏ); giữ một số ô đã giải mã trong RAM; thiếu ô thì vẽ tạm phần ô cha đã có;
   - không có địa chỉ ⇒ không tải gì; **không** tự chuyển sang nguồn khác.
3. `MapCanvas` chế độ GIS (`OpenGeo`):
   - khung nhìn `Viewport.Geo`; mở theo khung mặc định của bản đồ; "Vừa khung" (nút, phím Home) = về khung mặc định;
   - zoom 2 … zoom tối đa của bản đồ; lăn chuột / nút ± đổi một mức; tâm giữ trong vùng 102–118°E, 6–24°N;
   - vẽ ô nền rồi vẽ mục bằng `MapPainter` như mặt bằng; nhấp nháy chỉ vẽ lại vùng mục nháy;
   - chữ ghi công "© OpenStreetMap contributors" luôn hiện góc dưới phải (giấy phép ODbL);
   - gom cụm (khi xem, không khi sửa): mục gần nhau thành một dấu cụm có số mục, trạng thái nặng nhất, nháy khi có báo động; hàng rào không gom;
     bấm cụm ⇒ phóng tới mức các mục tách ra, hoặc xoè cụm (đã ở zoom tối đa / mục cách nhau < 25 m); xoè giữ tới khi đổi zoom hay bấm ra ngoài;
   - nhảy báo động tới mục trên GIS: đưa vào giữa, phóng ít nhất zoom 16 hoặc tới mức mục tách khỏi cụm (không quá zoom tối đa); vẫn chung cụm ở zoom tối đa ⇒ xoè cụm đó.
4. Trang Bản đồ:
   - bản đồ GIS không tải ảnh nền, không báo "chưa có ảnh nền";
   - dòng báo: chưa cấu hình địa chỉ Map Server; nền lỗi "Không tải được nền bản đồ từ <địa chỉ> — điểm và báo động vẫn hiển thị";
   - ô mức phóng hiện mức zoom (không phải %);
   - 03a chưa sửa được bản đồ GIS: nút "Sửa bản đồ" và "Bố trí" tắt khi đang xem bản đồ GIS (03b mở).
5. `--no-db`: thêm bản đồ GIS mẫu "Toàn quốc" (liên kết tới Tổng thể / Kho, đầu vào / camera ở Hà Nội, Đà Nẵng, TP.HCM, vài mục sát nhau để thấy gom cụm);
   địa chỉ Map Server mẫu `http://localhost:15020`.
6. Chữ hiển thị VI + EN.

## Yêu cầu / tiêu chí nghiệm thu — GIS-03b (sửa, cài đặt nền) — chủ dự án giao "Commit rồi làm 03b" 2026-12-06
1. Thêm bản đồ / thêm bản đồ con: chọn loại (mặt bằng / GIS) qua menu của nút.
2. Hộp thêm / sửa bản đồ GIS: tên, site, cha, ghi chú; **tâm** (một ô "vĩ độ, kinh độ", dán được "21.0285, 105.8542"), zoom mặc định, zoom tối đa
   (2–20); không có phần ảnh nền; sửa bản đồ giữ nguyên loại và khung. "Lấy khung đang xem" khi đang xem đúng bản đồ đó. Lõi kiểm lại.
3. Bố trí mục trên GIS (nút Bố trí mở cho GIS): không kéo được nhãn (luật GIS: nhãn không có độ lệch); khung Thuộc tính có ô "Vĩ độ, kinh độ" cho một mục biểu tượng
   (Enter / rời ô ⇒ dời mục, hoàn tác được); thêm bản đồ con nhanh dưới GIS đặt liên kết gần tâm khung mặc định (không phải góc thế giới).
4. Thanh xem GIS: vĩ / kinh độ dưới con trỏ, bấm để chép; ô tìm mục trên bản đồ đang xem (Enter ⇒ nhảy tới mục, mở thông tin).
5. Hộp "Cài đặt nền GIS" (nút trên đầu trang, quyền `map.edit`): địa chỉ Map Server (trống ⇒ gợi ý `http://localhost:15020`), nút "Kiểm tra" (`/health`, `/vietnam.json`,
   hết giờ 5 s, không chặn giao diện), kiểu nền tối / sáng (lưu theo máy, trong sở thích trang), "Xoá bộ đệm nền" (RAM + đĩa của CMS). Lưu địa chỉ qua lõi (`revision`, nhật ký).
6. Cây bản đồ: bản đồ GIS có dấu riêng (quả cầu).
7. Chữ VI + EN; test.
- **Chưa làm, chờ chủ dự án nói rõ:** "nút vị trí ba trạng thái" (kế hoạch 4.5) — trên máy Server không có GPS; cần biết ba trạng thái là gì.

## Được sửa — 03b
- `src/Server/CmsAlarmNext.Server.Ui/`: `Pages/MapPage.cs`, `Pages/MapDialogs.cs`, `Pages/MapEditPanel.cs`, `Pages/MapTreePanel.cs`, `Pages/MapGeoSettingsDialog.cs` (mới),
  `Maps/MapCanvas.cs`, `Maps/MapEditInput.cs`, `Maps/MapEditBridge.cs`, `Maps/GeoTiles.cs`, `Maps/GeoText.cs` (mới), `Data/Maps.cs`, `Preferences/UiPreferences.cs`,
  `Security/UiOperation.cs`, resx (chỉ thêm khoá)
- `src/Server/CmsAlarmNext.Server/Maps/MapCatalog.cs` (nối `SaveGeoSettingsAsync`)
- Ngoài phạm vi ban đầu, chủ dự án duyệt 2026-12-06 ("Đồng ý, sửa luôn"): `src/Server/CmsAlarmNext.Core/Maps/Model/MapWarnings.cs` + `tests/CmsAlarmNext.Core.Tests/MapRulesTests.cs`
- Test: `tests/CmsAlarmNext.Server.Ui.Tests/` các tệp Map*, `GeoMapCanvasTests.cs`, `GeoMapPageTests.cs` (mới)
- `docs/tasks/GIS-03-server-ui-gis.md`, `tiendotrienkhai.md`

## Được sửa — CHỈ các tệp này (03a)
- `Directory.Packages.props`; `src/Server/CmsAlarmNext.Server.Ui/CmsAlarmNext.Server.Ui.csproj`
- `src/Server/CmsAlarmNext.Server.Ui/Maps/GeoTiles.cs` (mới), `Maps/MapCanvas.cs`, `Maps/MapSceneBuilder.cs` (nếu cần cỡ cảnh GIS)
- `src/Server/CmsAlarmNext.Server.Ui/Pages/MapPage.cs`
- `src/Shared/CmsAlarmNext.MapView/IconShapes.cs` (hình "cluster"), `MapClusters.cs` (nếu cần)
- `src/Server/CmsAlarmNext.Server/Demo/DemoMaps.cs`
- `src/Server/CmsAlarmNext.Server.Ui/Resources/Strings.resx`, `Strings.en-US.resx` — chỉ thêm khoá mới
- Test: `tests/CmsAlarmNext.Server.Ui.Tests/GeoMapCanvasTests.cs` (mới), `tests/CmsAlarmNext.MapView.Tests/PainterTests.cs` (số hình có sẵn), test trang Bản đồ nếu kéo theo
- `docs/tasks/GIS-03-server-ui-gis.md`, `tiendotrienkhai.md`

## Không được
- Đổi lõi / CSDL (GIS-01, GIS-02 đã xong); gọi Map Server thật trong test tự động; dùng thư mục bộ đệm `GMap.NET` chung; commit khi chưa được yêu cầu; push.
- Sửa resx khi Codex đang làm HT-03 (hiện HT-03 chưa giao).

## Bẫy liên quan
- Gotcha 5 (`--artifacts-path`; ảnh giao diện chỉ `DrawToBitmap` / PrintWindow cửa sổ riêng), Gotcha 6 (CRLF).
- GMap.NET: `Id` provider là thuộc tính; constructor `GMapProvider` tự đăng ký và báo trùng ⇒ mỗi provider một thể hiện cho cả tiến trình.
  `GMapProvider.TileImageProxy` là trường **nội bộ** (không đặt được từ ngoài); gói Core dùng `DefaultImageProxy` — chỉ giữ byte ảnh ở `PureImage.Data`, CMS tự giải mã.
- Bộ đệm GMap (RAM + SQLite) khoá theo provider + ô, **không** theo địa chỉ: đổi địa chỉ Map Server mà cùng kiểu thì ô cũ trong bộ đệm vẫn hiện (cùng nội dung). Ô có trong
  bộ đệm không gọi máy chủ ⇒ máy chủ hỏng mà ô đã đệm thì không báo lỗi nền (nền vẫn hiện đúng).
- `GMaps.Instance` dùng chung cả tiến trình: đặt `Mode` / bộ đệm một lần, không đổi khi đóng trang.
- Ô về trên luồng nền: chỉ chạm control qua `BeginInvoke`; trang đã đóng thì bỏ.
- Bitmap ô dùng trên luồng giao diện, giải phóng khi bị đẩy khỏi bộ nhớ — không giải phóng ô đang vẽ (chỉ đẩy trên luồng giao diện).
- Nhấp nháy với nền ô: vẽ lại vùng nhỏ phải vẽ ô nền dưới vùng đó (không có ảnh "đã vẽ mịn" như mặt bằng) — chỉ vẽ các ô giao vùng.

## Tự kiểm
- `dotnet build CmsAlarmNext.sln --artifacts-path <tạm>` 0 cảnh báo; `dotnet test` MapView, Server.Ui, Core.
- Harness `DrawToBitmap` mở bản đồ GIS mẫu với Map Server của máy dev (nếu đang chạy ở `localhost:15020`) — chỉ đọc ô, không ghi gì ngoài bộ đệm CMS.

## Kết quả — người triển khai ghi

Claude, 2026-12-05, nhánh `main`, chủ dự án yêu cầu commit 2026-12-06 (GIS-02 `a64dbff`).

- GIS-03a đã làm theo yêu cầu 1–6:
  - Gói `GMap.NET.Core` 2.1.7 + `System.Data.SqlClient` 4.9.1 (chỉ `Server.Ui`).
  - `Maps/GeoTiles.cs`: `GeoTiles` (tải ở nền tối đa 4 ô, ô ra khỏi khung thì bỏ, giữ ≤ 320 ô, mượn ô cha tới 5 mức, ô lỗi chờ 15 s mới hỏi lại, ô ngoài vùng phủ nhớ "trống",
    đổi nguồn bỏ ô đã giữ); `GmapTileLoader` (GMap `ServerAndCache`, SQLite ở `%LocalAppData%\CMSAlarmNext\MapCache`, tự giải mã PNG sang 32 bpp PArgb);
    `VmsTileProvider` (`vms-dark` / `vms-bright`, GUID như VMSPro, 404 / 204 = không có ô, lỗi khác đếm vào `TileHealth`, địa chỉ đi theo từng lần tải).
  - `MapCanvas.OpenGeo`: khung mặc định, zoom 2 … tối đa (một nấc = một mức), tâm giữ trong 102–118°E, 6–24°N (nới thêm tâm mặc định), nền ô chỉ vẽ ô giao vùng vẽ lại,
    ghi công OSM; gom cụm khi xem (dấu `cluster` có số mục, trạng thái nặng nhất, nháy khi báo động), bấm cụm phóng / xoè, bấm ra ngoài thu lại; `CenterOn` GIS ≥ zoom 16
    hoặc tới mức tách cụm, vẫn chung cụm ở zoom tối đa thì xoè.
  - `MapPage`: GIS không tải ảnh, dòng báo "chưa cấu hình Map Server" / "không tải được nền từ …", ô zoom ghi "Mức n", nút Sửa / Bố trí tắt với bản đồ GIS (03b).
  - `--no-db`: bản đồ GIS "Toàn quốc" (liên kết Hà Nội / Đà Nẵng, mục TP.HCM, hai cặp mục sát nhau), địa chỉ mẫu `http://localhost:15020`.
  - Chữ VI + EN: `Map_GeoZoom`, `Map_GeoNoServer`, `Map_GeoTilesFailed`, `Map_Cluster`, `Map_ClusterAlarm`.
  - Thêm ngoài danh sách tệp (test kéo theo, cùng thư mục test trang Bản đồ): `MapCatalogsTests.cs` (mẫu nay 6 bản đồ). Test assembly đặt bộ tải ô không mạng cho mọi test
    (`GeoTiles.DefaultLoader`, `[ModuleInitializer]`) — không test nào gọi Map Server thật.
- Đã kiểm: `dotnet build CmsAlarmNext.sln --artifacts-path <tạm>` 0 cảnh báo; test MapView 107, Core 637, Infrastructure 304, DeviceGateway 63, Desktop.Presentation 117,
  Server.Ui 760 (+16: `GeoMapCanvasTests` 14, `MapPageTests` 2) — đạt hết.
- Harness `DrawToBitmap` (exe tạm ngoài repo) với GMap thật + Map Server máy dev `localhost:15020` (chỉ đọc ô): zoom 6 / 12 / 15 tải xong 0,3–0,7 s; vẽ cả khung 1000 × 700
  10–20 ms; dấu cụm hiện đúng; địa chỉ sai (`localhost:1`, vùng chưa đệm) ⇒ báo lỗi nền sau ~8 s; tiến trình thoát sạch mã 0; bộ đệm ghi vào `CMSAlarmNext\MapCache`,
  thư mục `GMap.NET` của VMSPro không bị ghi.
- Chưa kiểm: cửa sổ thật (F5) — kéo / lăn chuột / nhấp nháy trên nền ô, 150 % DPI; kiểu nền sáng (03b mới chọn được).

GIS-03a commit `d4ae072`. GIS-03b: Claude, 2026-12-06, nhánh `main`, commit "GIS-03b: …" theo yêu cầu chủ dự án 2026-12-06.

- GIS-03b đã làm theo yêu cầu 1–7:
  - Nút "Thêm bản đồ" / "Thêm bản đồ con" (và mục "Thêm bản đồ con" trên cây) mở menu chọn loại: "Bản đồ mặt bằng…" / "Bản đồ GIS…".
  - `MapEditDialog` bản đồ GIS: phần "Khung mặc định" thay phần ảnh nền — tâm một ô "vĩ độ, kinh độ" (`Maps/GeoText.cs`: nhận "21.0285, 105.8542", "21,0285; 105,8542",
    phân cách phẩy / chấm phẩy / khoảng trắng; ghi luôn bằng dấu chấm), "Mức zoom", "Zoom tối đa" (2–20), nút "Lấy khung đang xem" (chỉ khi sửa đúng bản đồ GIS đang mở;
    zoom làm tròn). Tâm gõ sai ⇒ báo ngay, không gửi; zoom mặc định > tối đa ⇒ lõi báo. Sửa bản đồ (cả mặt bằng) nay giữ mọi trường hộp không hiện (`current with {…}`).
  - Bố trí trên GIS: nút "Sửa bản đồ" / "Bố trí" mở cho GIS; kéo nhãn = kéo cả mục (luật GIS: nhãn không có độ lệch); khung Thuộc tính có ô "Vĩ độ, kinh độ" cho một biểu tượng
    (Enter / rời ô ⇒ dời, hoàn tác được; gõ sai tô đỏ; chữ chưa sửa thì không dời — tránh rời ô sau Hoàn tác áp lại vị trí cũ); thêm bản đồ con nhanh dưới GIS đặt liên kết ở tâm
    khung mặc định, mục sau cách ≈ 40 px ở zoom mặc định (`MapEditBridge.FreeSpot` thêm tâm / số vòng).
  - Thanh xem GIS: nhãn vĩ / kinh độ dưới con trỏ, **Ctrl + bấm** (không kéo) trên bản đồ ⇒ chép "vĩ độ, kinh độ" (bấm thường đã dùng để chọn / dời nên không chép mọi lần bấm);
    ô "Tìm mục trên bản đồ…" (Enter ⇒ mục đầu tiên có tên khớp, không phân biệt hoa thường / dấu, vào giữa + mở thông tin; Enter lại ⇒ mục khớp tiếp theo; không có ⇒ dòng trạng thái).
  - Hộp "Cài đặt nền GIS" (`Pages/MapGeoSettingsDialog.cs`, nút "Nền GIS" trên đầu trang, thao tác `Op_MapGeoSettings` quyền `map.edit`): địa chỉ (trống ⇒ gợi ý
    `http://localhost:15020`), "Kiểm tra" (`/health` rồi `/vietnam.json`, hết giờ 5 s, không chặn giao diện, bấm lại huỷ lần trước), kiểu nền Tối / Sáng (sở thích trang của máy,
    `MapPagePreferences.BrightTiles`), "Xoá bộ đệm nền" (ô đã giải mã + RAM GMap + SQLite `MapCache`, báo số ô). Lưu địa chỉ qua lõi `IMapCatalog.SaveGeoSettingsAsync`
    theo `revision` lúc mở hộp (nơi khác vừa đổi ⇒ báo, không ghi đè); địa chỉ không đổi ⇒ chỉ đóng hộp.
  - Cây bản đồ: dấu loại — quả cầu (GIS), bản đồ (mặt bằng).
  - Chữ VI + EN: `Op_MapGeoSettings`, `Map_GeoSettings`, `MapGeo_*` (15 khoá), `Map_KindFloor`, `Map_KindGeo`, `Map_SecGeoView`, `Map_GeoCenter`, `Map_GeoZoomDefault`,
    `Map_GeoMaxZoom`, `Map_GeoUseCurrentView`, `Map_GeoCenterInvalid`, `Map_PropLatLon`, `Map_CursorHint`, `Map_Copied`, `Map_FindItem`, `Map_FindNone`.
- Đã kiểm: `dotnet build CmsAlarmNext.sln --artifacts-path <tạm>` 0 cảnh báo; test MapView 107, Core 637, Infrastructure 304, DeviceGateway 63, Desktop.Presentation 117
  đạt hết; Server.Ui 784 / 785 (+25 `GeoMapPageTests`, 1 test `MapPageTests` đổi theo 03b) — lỗi duy nhất `StatTileTests.Wide_row_keeps_captions_on_one_line…` (chiều cao
  chữ 34 thay 17) **có sẵn ở `d4ae072`**: chạy lại trên worktree tạm tại HEAD cũng lỗi y hệt ⇒ do môi trường màn hình hiện tại, không do 03b (03a chạy đạt hôm trước).
- Harness `DrawToBitmap`: hộp "Cài đặt nền GIS", hộp thêm bản đồ GIS (VI, EN, báo tâm sai) hiện đúng, không tràn chữ.
- Chưa kiểm: cửa sổ thật (F5) — menu loại, bố trí kéo mục trên nền ô, ô vĩ / kinh độ, Ctrl + bấm chép, nút "Kiểm tra" với Map Server thật, kiểu nền sáng, 150 % DPI.
  Không có test tự động cho "kéo nhãn = kéo mục" (cần giả lập chuột trúng nhãn).
- Chưa làm (chờ chủ dự án): "nút vị trí ba trạng thái" (kế hoạch 4.5).
- Sửa thêm sau F5 của chủ dự án (2026-12-06): "Cần xem lại" của bản đồ GIS báo "Bản đồ chưa có ảnh nền" — lỗi lõi `MapWarnings.Review` (viết từ MAP-01, GIS-01 bỏ sót):
  nay chỉ báo thiếu ảnh với bản đồ mặt bằng; test `Geo_map_without_a_picture_is_not_a_warning`. Chạy lại: build 0 cảnh báo; Core 638, MapView 107, Infrastructure 304,
  DeviceGateway 63, Desktop.Presentation 117, Server.Ui 785 — đạt hết (lần này `StatTileTests` cũng đạt).
- Sửa bố cục sau review ảnh F5 (chủ dự án chọn phương án A, 2026-12-06): nút "Nền GIS" làm hàng nút đầu trang chiếm hết chỗ ⇒ tiêu đề bẻ dọc từng chữ, khung bản đồ bị ép.
  Đầu trang: cột tiêu đề theo chữ (không xuống dòng), nút lấy phần còn lại và xuống hàng khi hẹp (bỏ hai nhóm nút lồng, ẩn / hiện từng nút khi vào / thoát sửa).
  Thanh xem: ô tìm + nút phóng canh phải, hẹp thì xuống hàng, không đè tên bản đồ; vĩ / kinh độ con trỏ chuyển xuống góc phải dòng trạng thái; gợi ý đổi thành
  "Ctrl + bấm trên bản đồ để chép vĩ độ, kinh độ". Test `Header_keeps_the_title_on_one_line_and_wraps_buttons_when_narrow` (VI / EN × 1 024 / 1 280 px). Chạy lại: build
  0 cảnh báo; Server.Ui 789, các bộ khác như trên — đạt hết. Ảnh harness 1 024 / 1 280 VI / EN: tiêu đề một dòng, nút hàng hai khi hẹp.

## Kiểm tra — người kiểm tra ghi
