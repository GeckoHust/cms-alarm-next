# Kế hoạch — Bản đồ đợt 2: hoàn thiện mặt bằng + bản đồ GIS

> Ngày: 2026-12-05 · Người lập: Claude
> Trạng thái: **chủ dự án duyệt 2026-12-05**, nền GIS dùng **GMap.NET** (Q2 = B); các mục khác theo đề xuất (mục 8). Chưa có phiếu nào bắt đầu.
> Nối tiếp `Ke-hoach-ban-do.md`: MAP-01…05 đã commit; B4 là bộ vẽ GDI+ tự viết qua `IMapCanvas`; B5 là bản đồ ngoài trời dùng ViewPro Map Server.
> B4 vẫn áp cho **các mục** trên bản đồ. Riêng ô nền GIS giao cho GMap.NET.
> Client WPF: `Ke-hoach-client-truc-ban.md` (TB-09, TB-10).
> Yêu cầu chủ dự án 2026-12-05:
> - "triển khai module bản đồ, bao gồm bản đồ tĩnh và bản đồ GIS";
> - "tính năng map thì tham khảo map của VMSPro.Client";
> - "Dùng GMap.NET".

## 1. Hiện trạng (khảo sát code 2026-12-05)

| Phần | Có | Chưa có |
|---|---|---|
| Mặt bằng — Server UI | Xem và sửa (MAP-01…05): cây bản đồ có đường dẫn, ảnh nền trong CSDL, đặt DI / DO / camera / liên kết bản đồ / hàng rào, thư viện icon, nhãn, trạng thái sống, `MapAlarmTracker`, `MapJump` (lõi) | **MAP-06**: dải báo động, nhảy tới, nhấp nháy trên trang, lệnh thử, số mục ở hộp xoá |
| Mặt bằng — client WPF | Tab Bản đồ là khung chỗ (TB-02) | TB-09 (mặt vẽ WPF), TB-10 (bản đồ trực ban); `Client.Sdk` chưa có `IMapApi` |
| GIS | `maps.kind` chừa chỗ (CHECK `kind = 'floor'`); toạ độ mục `x`, `y` kiểu `double precision`, trong khoảng 0..1 | Mọi thứ còn lại; site chưa có toạ độ |
| Bộ vẽ chung `MapView` | `Viewport` (ảnh ↔ màn hình, bất biến), `MapLayout`, `HitTester`, `MapPainter`, `MapEditor`; icon và nhãn theo DPI, **không** theo mức phóng | Khung nhìn theo toạ độ địa lý; hướng camera; gom cụm |

**ViewPro Map Server** (repo `map_server`, Windows Service cổng 15020; máy dev đang chạy, `/health` ổn)
- Ô ảnh PNG 256 px: `/raster/{vms-dark|vms-bright}/{z}/{x}/{y}.png`.
- Dữ liệu thật tới mức 14, mức cao hơn máy chủ tự phóng to. VMSPro đo được mức 19–20 vẫn có ảnh.
- Vùng phủ 102–118°E, 6–24°N.
- Mọi điểm vào đã lọc chủ quyền Hoàng Sa – Trường Sa.
- **Không** có ảnh vệ tinh.

## 2. Đối chiếu bản đồ VMSPro.Client

**Nguồn đã đọc** (`D:\My Projects\VMSPro`):
- Mã: `VMS.Client` (`DigitalMapControl`, `GisMapControl`, `MapConfigDialog`, `MapViewModel`, `LocalVmsMapProvider`), `TblMap`.
- Kế hoạch: `docs/Ke-hoach-IO-tren-ban-do.md`, `docs/Ke-hoach-Giam-sat-theo-tuyen.md`.
- Hướng dẫn sử dụng, mục "Digital Map".

**VMSPro.Client làm thế nào**
- Nền tảng: .NET 10 WPF.
- Bản đồ GIS dùng **GMap.NET 2.1.7** (`GMap.NET.WinPresentation`). Ghim vẽ bằng `FrameworkElement` tự vẽ, gắn vào `GMapMarker`.
- Hai loại bản đồ, phân biệt bằng `MapType` (1 = mặt bằng, 0 = GIS). Bản đồ có cha / con.
- Thiết lập GIS lưu **theo từng bản đồ**: tâm, mức phóng mặc định, mức phóng tối đa, nhà cung cấp, có hiện tên camera không.
- Vị trí:
  - Camera trên GIS lấy toạ độ của **chính camera**.
  - Camera trên mặt bằng và mọi IO lưu **theo từng bản đồ**.
- Nhà cung cấp nền:
  - Có Google (bản đồ / vệ tinh / lai / địa hình), OSM và "Bản đồ Offline" (Map Server nội bộ).
  - Địa chỉ Map Server và kiểu sáng / tối **lưu theo máy**.
  - Map Server chưa cấu hình thì tự **rơi về Google**.
  - Bộ đệm ô trên đĩa (SQLite của GMap) đặt ở `<thư mục chương trình>\MapCache`.

| # | Tính năng VMSPro | CMS Alarm Next (đã duyệt) | Lý do |
|---|---|---|---|
| V1 | Hai loại bản đồ trong cùng cây, chọn loại khi thêm | **Lấy** | Như `maps.kind` đã chừa |
| V2 | Cây bản đồ, đường dẫn, chip bản đồ con, gộp trạng thái lên cây | Đã có ở MAP-04 — **giữ** | — |
| V3 | Bản đồ con đặt trên bản đồ cha (GIS dùng tâm bản đồ con), khung "chưa đặt" | Đã có theo cách khác: mục **liên kết bản đồ** có vị trí riêng, nằm trong tab "Chưa đặt lên bản đồ" — **giữ** | Một bản đồ con đặt được ở nhiều nơi |
| V4 | Thiết lập GIS theo bản đồ: tâm, zoom mặc định, **zoom tối đa** | **Lấy** cả ba | — |
| V5 | "Lưu khung đang xem làm mặc định"; nút vị trí ba trạng thái; vừa mọi điểm | **Lấy** | Thao tác quen của VMSPro |
| V6 | Hướng camera: **nón góc nhìn** (FOV), xoay bằng menu / kéo | **Lấy** cho mặt bằng và GIS (MAP-07) | — |
| V7 | **Gom cụm** (ô 70 px) và **xoè** cụm (spiderfy) | **Lấy** cho GIS. Cụm mang **trạng thái nặng nhất** + số báo động | Báo động không được nấp trong cụm |
| V8 | Hiện / ẩn tên theo bản đồ | Đã có nút Nhãn — **giữ** | — |
| V9 | Google / OSM trực tuyến, tự rơi về Google | **Không lấy** | Trái điều khoản Google Maps Platform. Ô OSM công cộng đã chốt không dùng (điều khoản, chủ quyền). Phòng trực có thể không có Internet. Rơi về nguồn khác mà người dùng không biết |
| V10 | Kiểu sáng / tối theo máy, **hai provider hai GUID** để bộ đệm không lẫn | **Lấy**, dùng **đúng GUID của VMSPro**; mặc định `vms-dark` | — |
| V11 | Địa chỉ Map Server lưu theo máy | **Lấy một phần**: Server giữ địa chỉ mặc định trong CSDL, máy trạm ghi đè được | Cài một chỗ là chạy; máy ở mạng khác tự sửa được |
| V12 | Bộ đệm ô trên đĩa (SQLite của GMap) | **Lấy** (đổi so với bản trước, vì GMap có sẵn): đặt ở `%LocalAppData%\CMSAlarmNext\MapCache` — không ở thư mục chương trình (Program Files không ghi được), có nút "Xoá bộ đệm nền". **Không** lấy "chỉ dùng bộ đệm" / "tải trước" | Map Server tạm dừng thì vùng đã xem vẫn có nền |
| V13 | Tìm địa điểm qua Nominatim (Internet) | **Không lấy**. Thay bằng ô tìm **cục bộ**: mục, site, bản đồ, 23 điểm hải đảo | Không gửi dữ liệu ra ngoài |
| V14 | Vị trí camera GIS là thuộc tính của camera | **Không lấy**: mọi mục đặt **theo từng bản đồ** | Một mô hình cho mọi loại mục |
| V15 | Màu IO kiểu VMSPro | Giữ bảng trạng thái của CMS (MAP-01) | Đã duyệt |
| V16 | Bật / tắt / xung đầu ra từ bản đồ | **Để sau** (G1-A5) | — |
| V17 | Xem nhanh video, PTZ, gửi lên màn hình, khoanh vùng, giám sát theo tuyến | **Để sau** (C2) | CMS chưa có luồng video |
| V18 | Tải ảnh nền thử lại có backoff | **Lấy** cho client | — |

## 3. Phạm vi

**Làm**
- Mặt bằng:
  - MAP-06 trên Server UI.
  - MAP-07: hướng camera.
  - Client xem bản đồ: TB-09, TB-10.
- GIS:
  - Thêm **loại bản đồ GIS**: nền GMap.NET lấy ô từ Map Server.
  - Đặt DI / DO / camera / liên kết bản đồ / hàng rào / Site theo vĩ độ, kinh độ.
  - Cấu hình và sửa ở Server UI; xem ở Server UI và client.
  - Báo động nhấp nháy và nhảy tới, như mặt bằng.
  - Các mục "Lấy" ở mục 2.

**Không làm đợt này**
- Các mục "Không lấy" và "Để sau" ở mục 2.
- Xoay / nghiêng bản đồ; vùng ngoài dữ liệu Map Server; đa giác khu vực.
- Web, mobile.
- Server làm proxy ô nền (để C2).
- Kéo nhãn trên GIS.
- Nhập vị trí site từ Excel.

## 4. Thiết kế

### 4.1 Nền GIS bằng GMap.NET — đã thử trên máy dev (2026-12-05)

**Cách chia việc**
- GMap.NET lo **nền**: tải ô, bộ đệm RAM + đĩa, kéo, phóng (cả mức lẻ), giới hạn vùng.
- `MapView` của CMS lo **mọi mục** (icon, trạng thái, nhấp nháy, hàng rào, nón camera, cụm, chọn, sửa). Mục được vẽ đè lên GMap qua `IMapCanvas`:
  - Server UI: lớp con `GMapControl` (WinForms), ghi đè `OnPaintOverlays(Graphics)`, vẽ bằng `GdiMapCanvas` có sẵn.
  - Client: lớp con `GMapControl` (WPF), ghi đè `OnRender(DrawingContext)`, vẽ bằng mặt vẽ WPF của TB-09.
- Lý do **không** dùng `GMapMarker` như VMSPro: mặt bằng và GIS dùng chung một bộ vẽ, một bảng trạng thái, một bộ chọn / sửa. Nếu dùng `GMapMarker`, WinForms và WPF mỗi bên phải viết lại phần vẽ ghim.

**Bản thử** (thư mục tạm, không vào repo)
- Hai project `net10.0-windows`, gói `GMap.NET.WinForms` / `GMap.NET.WinPresentation` 2.1.7.
- Provider trỏ `localhost:15020/raster/vms-dark`.
- Kết quả:
  - WinForms: ô nền tải đủ, zoom lẻ 12,5 chạy, `OnPaintOverlays` vẽ đúng vị trí Hà Nội.
  - WPF: zoom 13, `OnRender` vẽ đúng vị trí Đà Nẵng.
  - Cả hai đóng sạch, mã thoát 0.
  - Đặt `AccessMode.ServerOnly` thì không ghi gì vào `%LocalAppData%\GMap.NET` (thư mục này có sẵn từ VMSPro).

**Gói và phụ thuộc** (khai báo ở `Directory.Packages.props`)
- `GMap.NET.WinForms` 2.1.7 cho Server.Ui; `GMap.NET.WinPresentation` 2.1.7 cho Desktop. Cả hai kéo theo `GMap.NET.Core` 2.1.7.
- GMap.NET.Core kéo theo `System.Data.SqlClient` **4.8.3**: có lỗ hổng (GHSA-98g6-xh36-x2p7 mức cao, GHSA-8g2p-5pqh-5jmc). Do `TreatWarningsAsErrors`, build **đỏ** (NU1903 / NU1902).
  ⇒ Thêm tham chiếu trực tiếp `System.Data.SqlClient` **4.9.1** ở hai project trên, giống VMSPro. Đã thử: build 0 cảnh báo.
- Đi kèm thêm khoảng 18 MB: `System.Data.SQLite` 1.0.115.5 (thư viện native x64 / x86), EntityFramework 6, `Newtonsoft.Json`.
  Chỉ có ở Server.Ui và Desktop. Core, Infrastructure và `MapView` **không** tham chiếu GMap (thêm luật kiến trúc khi có G0-B).
- Giấy phép GMap.NET: gói yêu cầu chấp nhận giấy phép; công ty đã phát hành VMSPro có dùng gói này. Ghi tên gói và giấy phép vào tài liệu bộ cài khi đóng gói.

**Bẫy GMap.NET** (lấy từ code VMSPro; ghi vào phiếu)
- Provider: `Id` phải viết dạng thuộc tính `=> new Guid(...)`, **không** dùng trường static. Lý do: constructor của `GMapProvider` đọc `Id` ngay khi tạo `Instance`, lúc đó trường static còn rỗng ⇒ lỗi "provider id already exists".
- GUID: `vms-bright` = `A7F841B2-5421-4E65-B4E9-91C7924AE71A`, `vms-dark` = `C4E8F2A1-9B37-4D6E-8F1C-2A5B7D93E064` (như VMSPro). Hai kiểu hai GUID để bộ đệm không lẫn.
- `GMaps.Instance` dùng chung cả tiến trình:
  - đặt `Mode` một lần lúc khởi động; không đổi `Mode` khi đóng control;
  - khi đóng control gọi cả `GMaps.Instance.CancelTileCaching()` và `Manager.CancelTileCaching()`, rồi mới `Dispose`.
- Nút kéo bản đồ: WPF mặc định là chuột **phải** ⇒ đặt `DragButton` trái. Khi đang kéo một mục (chế độ sửa) thì `CanDragMap = false`.
- `GetTileImage` chạy trên luồng nền của GMap ⇒ provider không được ném lỗi ra ngoài. Đếm lỗi để báo trạng thái nguồn; đọc địa chỉ theo cách an toàn luồng.
- Bỏ chữ / màu "ô trống" mặc định của GMap (`EmptyTileText`, `EmptyTileColor`); để chữ ghi công là `Copyright` của provider.
- `ToImage()` của WinForms trả ảnh trắng khi cửa sổ nằm ngoài màn hình ⇒ test chụp dùng `DrawToBitmap`.

### 4.2 Toạ độ và dữ liệu

- **Lưu vị trí:** `x`, `y` chuẩn hoá 0..1 theo **Web Mercator**, cùng phép chiếu mà GMap dùng (`MercatorProjection`):
  - `x = (kinh độ + 180) / 360`
  - `y = (1 − ln(tan φ + sec φ) / π) / 2`
- Nhờ vậy dùng lại nguyên `MapPoint`, `MapItem`, hàng rào, CHECK `x/y`, `HitTester`, `MapLayout`, `MapEditor`. Sai số với `double` dưới 1 mm.
- Màn hình hiển thị và cho nhập **vĩ / kinh độ**. Đổi qua lại ở một chỗ: `WebMercator` trong Core; `MapView` có một bản sao kèm test đối chiếu.
- Core:
  - `MapDraft` thêm `Kind` (`Floor` / `Geo`) và `GeoView? DefaultView`: tâm, zoom mặc định, zoom tối đa (V4).
  - Luật cho bản đồ GIS:
    - không có ảnh nền;
    - bắt buộc có khung mặc định; zoom trong 2–20, mặc định 18; zoom mặc định ≤ zoom tối đa;
    - vĩ độ trong ±85,05°;
    - nhãn không có độ lệch.
  - Cha / con tự do. Ví dụ: GIS "Toàn quốc" → mặt bằng "Kho A" → "Tầng 1".
- **Migration `GeoMaps`** (có Up / Down, idempotent):
  - `ck_maps_kind IN ('floor', 'geo')`.
  - Thêm cột `geo_lat`, `geo_lon`, `geo_zoom`, `geo_max_zoom`. CHECK theo `kind`; bản đồ `geo` phải có `image_id` NULL.
  - Bảng `map_settings`: một dòng, có `revision`, chứa `tile_base_url`. Thuộc module Bản đồ, **không** đụng `Core/Settings`.
  - Down: xoá bản đồ GIS rồi mới bỏ cột. Phiếu ghi rõ là mất dữ liệu GIS.
- **GIS-04:** `map_items` thêm loại `'SIT'` và cột `site_id`.
- **MAP-07:** `map_items` thêm `direction` (0–359, NULL = không vẽ nón) và `view_angle` (10–180, mặc định 60), chỉ dùng cho camera.

### 4.3 Khung nhìn, nhấp nháy, gom cụm, lỗi nền

- **Khung nhìn GIS = trạng thái của GMap.**
  - `Viewport` thêm cách dựng "GIS" từ tâm (vĩ / kinh độ), zoom lẻ và cỡ khung: ảnh 256 × 256 là cả thế giới ở zoom 0, tỉ lệ = 2^zoom, **không** tự kẹp (GMap đã giới hạn zoom và vùng).
  - Mỗi lần GMap đổi vị trí hoặc zoom thì dựng lại `MapLayout`.
  - Test đối chiếu với `FromLatLngToLocal` của GMap, sai lệch ≤ 1 px.
  - Mặt bằng giữ nguyên `Viewport` hiện có; 78 test `MapView` không đổi.
- **Giới hạn của GMap:**
  - `MinZoom` 2; `MaxZoom` lấy theo zoom tối đa của bản đồ.
  - `BoundsOfMap` lấy `bounds` của TileJSON cộng lề, mặc định 102–118°E, 6–24°N.
  - Lăn chuột phóng quanh con trỏ.
- **Nhấp nháy:** cùng nhịp 500 ms như mặt bằng. Mỗi nhịp chỉ vẽ lại **vùng của các mục đang nháy**, ô nền lấy từ bộ đệm RAM của GMap.
  Đo ở GIS-03. Nếu chậm thì tách lớp mục thành control trong suốt nằm trên GMap.
- **Gom cụm (V7)**, thuần trong `MapView`:
  - Lưới 70 px theo màn hình, tính lại khi đổi zoom.
  - Cụm mang **trạng thái nặng nhất** (báo động > mất kết nối > không rõ > kích hoạt > bình thường) và số báo động; cụm có báo động thì nháy.
  - Bấm vào cụm ⇒ phóng tới mức các mục tách ra. Đã ở zoom tối đa, hoặc các mục cách nhau dưới 25 m ⇒ xoè cụm.
  - Hàng rào không gom.
  - Nhảy báo động tới một mục trong cụm ⇒ phóng tới mức mục đó tách khỏi cụm.
- **Bộ đệm (V12):**
  - `AccessMode.ServerAndCache`; `CacheLocation` = `%LocalAppData%\CMSAlarmNext\MapCache`.
  - Server UI và client dùng thư mục riêng của CMS, **không** dùng thư mục `GMap.NET` chung với VMSPro.
- **An toàn — lỗi nền không được che điểm hay báo động:**
  - Provider đếm ô lỗi liên tiếp. Từ 5 ô lỗi trở lên thì báo "Nền bản đồ lỗi"; tải được một ô thì về bình thường.
  - Khi lỗi, mục vẫn vẽ trên nền trống, dải báo động vẫn chạy.
  - Banner ghi: "Không tải được nền bản đồ từ <địa chỉ> — điểm và báo động vẫn hiển thị".
  - **Không** tự chuyển sang nguồn khác (V9).
  - Test không gọi Map Server thật: test phần thuần (khung nhìn, cụm, đếm lỗi); phần GMap kiểm bằng tay hoặc harness với Map Server của máy dev.
- **Ghi công:** "© OpenStreetMap contributors" (`Copyright` của provider), luôn hiện. Bắt buộc theo giấy phép ODbL.

### 4.4 Đối tượng trên GIS, trạng thái, báo động

- **Giống mặt bằng:**
  - DI: điểm, hoặc hàng rào nối các điểm vĩ / kinh độ;
  - DO;
  - camera, có nón góc nhìn (MAP-07);
  - liên kết bản đồ, có chấm đếm báo động của bản đồ con.
- **Site (GIS-04):**
  - Icon site. Trạng thái gộp từ các đầu vào thuộc site:
    - báo động đang giữ ⇒ đỏ nháy, kèm số;
    - có thiết bị mất kết nối ⇒ cam;
    - huy hiệu ARM / DISARM / "?".
  - Bấm đúp ⇒ mở mặt bằng gốc của site.
- **Nhảy báo động:** tới bản đồ **sâu nhất** có đầu vào đó.
  - Đầu vào chỉ có trên mặt bằng con ⇒ nhảy vào mặt bằng. Trên GIS, liên kết hoặc site chứa đầu vào đó nháy.
  - Đầu vào đặt thẳng trên GIS ⇒ đưa vào giữa khung, phóng ít nhất tới zoom 16 (hoặc tới mức mục tách khỏi cụm).

### 4.5 Giao diện

**Server UI — trang "Bản đồ, giám sát"**
- Cây bản đồ có icon theo loại. "Thêm bản đồ" cho chọn loại.
- Bản đồ GIS có các thiết lập: tâm, zoom mặc định, zoom tối đa. Mặc định là Việt Nam, zoom 6.
- Thanh công cụ GIS:
  - mức zoom;
  - vĩ / kinh độ dưới con trỏ, bấm để chép;
  - nút vị trí ba trạng thái;
  - ô tìm cục bộ;
  - khi đang sửa: nút "Lấy khung đang xem làm mặc định".
- Khung Thuộc tính có ô **Vĩ độ, Kinh độ**; dán được chuỗi dạng "21.0285, 105.8542".
- Camera: kéo tay cầm để xoay hướng; có ô Hướng (°) và Góc nhìn (°).
- Hộp "Cài đặt nền GIS" (quyền `map.edit`):
  - địa chỉ Map Server mặc định;
  - nút "Kiểm tra", gọi `/health` và `/vietnam.json`;
  - kiểu sáng / tối, lưu theo máy;
  - nút "Xoá bộ đệm nền".

**Client WPF — tab Bản đồ**
- Cây bản đồ. Mặt bằng và GIS hiện trong cùng một khung, cùng nhấp nháy, cùng tuỳ chọn "Tự chuyển".
- Nút vị trí và ô tìm cục bộ.
- Chỉ xem, không sửa.
- Hộp Cài đặt (TB-14) thêm: kiểu nền, ghi đè địa chỉ Map Server, xoá bộ đệm nền.

Chữ hiển thị có đủ VI + EN trong cả hai bộ resx.

### 4.6 Client lấy dữ liệu bản đồ

- `Client.Sdk` thêm `IMapApi`:
  - danh mục, mục, trạng thái, báo động bản đồ;
  - ảnh nền và icon, lấy theo id;
  - `GeoSettings { TileBaseUrl, Attribution }`.
- Backend giả: 3 mặt bằng và 1 GIS "Toàn quốc", site ở Hà Nội, Đà Nẵng, TP.HCM…; có vài site sát nhau để thử gom cụm.
- Client tải ô trực tiếp từ Map Server. Địa chỉ lấy theo thứ tự: ghi đè của máy → địa chỉ Server trả về.
  - Chế độ giả: `Client:MapServerUrl` trong `appsettings.Development.json`, mặc định `http://localhost:15020`.
- Map Server không tới được ⇒ hiện banner, **không** chặn trực ban.

## 5. Phiếu

| Phiếu | Nội dung | Phụ thuộc | Ước lượng |
|---|---|---|---|
| **MAP-06** | Server UI: dải báo động, nhảy, nhấp nháy, lệnh thử báo động giả (`--no-db`), số mục ở hộp xoá thiết bị / kênh / camera — theo `Ke-hoach-ban-do.md` | — | 12 tệp, 1 300 dòng |
| **GIS-01** | Core: `MapKind`, `GeoView`, `WebMercator`, luật GIS. `MapView`: `Viewport` kiểu GIS, gom cụm, đếm lỗi nền (+ test) | — | 10 tệp, 1 000 dòng |
| **GIS-02** | Migration `GeoMaps`, `map_settings`, nơi lưu EF và nơi lưu trong bộ nhớ, test PostgreSQL (chủ dự án chạy) | GIS-01 | 8 tệp, 700 dòng |
| **GIS-03** | Server UI: gói GMap.NET.WinForms + ghim SqlClient; `GeoMapCanvas` (lớp con `GMapControl`, provider sáng / tối); thêm / sửa bản đồ GIS; sửa mục theo vĩ / kinh độ; nút vị trí; tìm cục bộ; gom cụm; "Cài đặt nền GIS"; bộ đệm; banner lỗi nền; GIS mẫu ở `--no-db`. **Dừng cho chủ dự án xem F5** | GIS-02, MAP-06 | 14 tệp, 1 800 dòng |
| **MAP-07** | Hướng camera: cột `direction`, `view_angle`; vẽ nón; tay cầm xoay khi sửa; cả mặt bằng và GIS | GIS-02 | 9 tệp, 700 dòng |
| **GIS-04** | Mục Site: loại `SIT`, trạng thái gộp, ARM, bấm đúp mở mặt bằng; migration nhỏ | GIS-03 | 10 tệp, 900 dòng |
| **TB-09** | Mặt vẽ WPF `IMapCanvas` (`DrawingContext`, cache `DrawingGroup`, cung GDI+, ảnh EXIF, nhấp nháy hai lớp) + control xem mặt bằng | — | 8 tệp, 1 000 dòng |
| **TB-10** | `IMapApi` + bản đồ giả; tab Bản đồ trực ban: cây, dựng cảnh, chép `MapJump`, "Tự chuyển", tải ảnh thử lại | TB-09 | 14 tệp, 1 500 dòng |
| **GIS-05** | Client: gói GMap.NET.WinPresentation + ghim SqlClient; lớp con `GMapControl` WPF vẽ mục bằng mặt vẽ TB-09; GIS trong tab Bản đồ; nút vị trí; tìm cục bộ; banner; Cài đặt nền; GIS giả "Toàn quốc" | GIS-01, TB-10 | 10 tệp, 1 000 dòng |

**Thứ tự** (một tài khoản, đã duyệt): MAP-06 → GIS-01 → GIS-02 → GIS-03 → MAP-07 → GIS-04 → TB-09 → TB-10 → GIS-05.

**Hai tài khoản:** sau GIS-01, chia hai luồng không chung tệp:
- luồng Server: MAP-06, GIS-02, GIS-03, MAP-07, GIS-04;
- luồng client: TB-09, TB-10, GIS-05.

**Trùng tệp với Codex:** HT-03 sửa resx Server UI ⇒ không làm MAP-06, GIS-03, MAP-07, GIS-04 khi Codex đang làm HT-03.

**Mỗi phiếu:**
- build / test với `--artifacts-path` (Gotcha 5); 0 cảnh báo; CRLF; chữ VI + EN;
- ghi Kết quả và cập nhật `tiendotrienkhai.md`;
- không commit khi chưa được yêu cầu;
- Codex review theo nhóm.

## 6. Kiểm chứng

**Test thuần**
- `WebMercator`: khứ hồi, Hà Nội, ±85,0511°, kinh tuyến 180; khớp `MercatorProjection` của GMap.
- `Viewport` GIS: đối chiếu `FromLatLngToLocal` ở nhiều mức zoom, kể cả zoom lẻ.
- Gom cụm: trạng thái nặng nhất; báo động nằm trong cụm; nhảy tới mục nằm trong cụm.
- Đếm lỗi nền: chuyển trạng thái đúng ngưỡng.
- Luật GIS; nón góc nhìn; trạng thái gộp của Site; quy tắc nhảy khi có GIS.

**Khác**
- Test PostgreSQL cho migration: **chủ dự án chạy**.
- Harness GMap dùng Map Server của máy dev (`localhost:15020`, chỉ đọc). Chụp bằng `DrawToBitmap` / `RenderTargetBitmap` ngoài màn hình. Không thiết bị thật (D8).
- Đo: kéo, phóng, nhấp nháy GIS ở 1080p, 2 000 mục, mục tiêu ≤ 30 ms một khung.
- So thao tác với VMSPro.Client; chủ dự án xem F5.

**Chưa kiểm được**
- Map Server đặt ở máy khác.
- Màn hình 4K thật.
- Nhiều máy trạm cùng tải khi bộ đệm của Map Server còn trống.

## 7. Rủi ro

- **GMap.NET 2.1.7 đã cũ, không còn bản mới.** VMSPro chạy được trên .NET 10; bản thử ở đây cũng đạt. Mọi chỗ dùng GMap gói trong lớp con `GMapControl` của từng app ⇒ thay được mà không đụng `MapView` hay Core.
- **Phụ thuộc nặng và có lỗ hổng** (SqlClient 4.8.3 ⇒ ghim 4.9.1; EF6, SQLite đi kèm). Kiểm NuGet audit mỗi lần build; nâng bản thì làm phiếu riêng.
- Vẽ mục đè lên GMap: nhấp nháy làm GMap vẽ lại ⇒ đo ở GIS-03; có sẵn đường lùi (mục 4.3).
- Sửa `Viewport` dùng chung có thể làm hỏng mặt bằng ⇒ giữ 78 test, cách dựng GIS tách riêng.
- Thiếu ghi công OSM là vi phạm giấy phép ⇒ kiểm ở mỗi lần F5.

## 8. Quyết định của chủ dự án (2026-12-05)

| # | Câu hỏi | Chốt |
|---|---|---|
| Q1 | Phạm vi ứng dụng | Cấu hình + xem ở Server UI; client chỉ xem |
| Q2 | Cách vẽ nền | **GMap.NET** (chủ dự án chọn) — GMap lo nền, `MapView` vẽ mục đè lên (mục 4.1) |
| Q3 | Mục Site trên GIS | Làm (GIS-04) |
| Q4 | Lưu vị trí | `x`, `y` theo Web Mercator; màn hình hiện vĩ / kinh độ |
| Q5 | Địa chỉ Map Server | Mặc định lưu CSDL (`map_settings`); máy trạm ghi đè được |
| Q6 | Nền trực tuyến (Google, OSM, vệ tinh) | Không; chỉ Map Server nội bộ. Cần vệ tinh thì làm phiếu riêng với nguồn có giấy phép |
| Q7 | Bảng đối chiếu VMSPro | Theo cột "CMS Alarm Next". V12 (bộ đệm đĩa) đổi sang **Lấy** vì GMap có sẵn |
| Q8 | Thứ tự, người làm | Theo mục 5; Claude làm; bắt đầu MAP-06 |
