# Kế hoạch — Bản đồ client WPF theo VMSPro.Client

> Trạng thái: **đã duyệt 2026-12-06** — Q1–Q8 theo cột "Đề xuất". Người lập: Claude, 2026-12-06. Phiếu: `docs/tasks/VMC-1-bo-cuc-thao-tac.md` (đã commit), `docs/tasks/VMC-2-nguon-nen.md` (đã commit `6d7095b`), `docs/tasks/VMC-3-luu-khung-mac-dinh.md` (đã commit; phần Server theo phiếu API bản đồ Client Gateway).
> Căn cứ: yêu cầu chủ dự án 2026-12-06 "phần map trên client học hoàn toàn theo vmspro.client" + trả lời 4 câu hỏi cùng ngày (mục 1).
> Mã VMSPro đã đọc (chỉ đọc, `D:\My Projects\VMSPro`, HEAD `2c674c0b`): `VMS.Client/Controls/GisMapControl.xaml(.cs)`, `DigitalMapControl.xaml(.cs)`,
> `Helpers/GisMapProviderHelper.cs`, `LocalVmsMapProvider.cs`, `Dialogs/OfflineMapConfigDialog.xaml`, `MainWindow.xaml` (cây bản đồ).
> Liên quan: `Ke-hoach-ban-do-gis.md` (bảng V1–V18 — kế hoạch này **thay** các dòng V5, V9, V12, V13 cho client), phiếu `GIS-05`, `TB-10`.

## 1. Chủ dự án đã chốt (2026-12-06)

| # | Câu hỏi | Chốt |
|---|---|---|
| C1 | "Học hoàn toàn" tới mức nào | **Giao diện + thao tác** như VMSPro. **Giữ bộ vẽ chung** (`MapView` — ghim / cụm / nón giống Server UI), không chuyển sang `GMapMarker` |
| C2 | Nền Google / OSM trực tuyến, tìm địa điểm Nominatim (V9, V13 trước đây "Không lấy") | **Lấy như VMSPro** — chủ dự án nhận rủi ro điều khoản Google Maps / OSM tile policy và việc gửi chữ tìm kiếm ra Internet |
| C3 | Chức năng cần ghi Server / chưa có nền tảng | Làm: **Lưu khung đang xem làm mặc định**, **Tải trước vùng + chế độ offline**, **Ctrl + kéo chọn vùng**. Để sau: popup video / PTZ |
| C4 | GIS-05b | Đã commit trước (`7609ef1`); đợt này sửa tiếp trên đó |

## 2. VMSPro.Client làm thế nào (phần client sẽ chép)

**Bố cục chung**
- Bản đồ chiếm cả vùng; mọi nút **nổi trên bản đồ**, không có thanh công cụ riêng.
- Thanh **breadcrumb** trên cùng: nút "lên cha" + đường dẫn, mỗi cấp cha **bấm được** để nhảy lên; ẩn khi chỉ có một cấp.
- Huy hiệu nổi góc trên phải: số camera trên bản đồ (`📹 12 camera`).
- Bản đồ con **chưa đặt** lên bản đồ cha: khung nổi góc dưới trái liệt kê, bấm đúp để mở.

**GIS** (`GisMapControl`)
- Góc trên trái: **ô tìm** nổi (270 px, Enter / nút kính lúp — tìm địa điểm qua Nominatim, tới zoom ≥ 14); combo **nhà cung cấp** (ẩn, hiện khi bấm nút bánh răng);
  nút **cờ lê** sửa địa chỉ Map Server (chỉ khi đang dùng "Bản đồ Offline").
- Góc trên phải: cột nút 32 × 32 — **+**, **−**, **vị trí** (hai trạng thái: về khung đã lưu ↔ vừa mọi điểm), **lưu khung**, **tải trước**, **offline**, **bánh răng**
  (hiện / ẩn combo nhà cung cấp); dưới cột là nhãn `Zoom: 12`.
- Đáy giữa: dòng gợi ý "Kéo để dời | Lăn để phóng | Ctrl + kéo để chọn vùng", mờ dần sau 5 s.
- Chuột: kéo trái = dời (GMap); lăn = **0,5 mức**, giữ điểm dưới con trỏ; Ctrl + kéo = khung chọn (bỏ qua nếu kéo < 5 px).
- Tới một điểm (báo động, tìm, chọn từ danh sách): **bay mượt 1,2 s** (ease-in-out cubic) tới zoom ≥ 17, **vòng đỏ 46 px nháy 3 nhịp**; điểm trong cụm thì tự xoè.
- Gom cụm ô **70 px**, xoè khi cách nhau < 25 m (CMS đang 25 m — giữ).
- Nhà cung cấp: Google Map / Satellite / Hybrid / Terrain (`gl=VN`), OpenStreetMap, "Bản đồ Offline" (Map Server, sáng / tối). **Lưu theo từng bản đồ** trong CSDL;
  chưa chọn hoặc Map Server chưa có địa chỉ ⇒ **Google Map**. Dùng Map Server thì ẩn nút tải trước / offline (và tắt offline nếu đang bật).
- Tải trước: ô của vùng đang xem từ zoom hiện tại tới +3 vào bộ đệm. Offline: `AccessMode.CacheOnly` (bấm lại để về `ServerAndCache`).
- Lưu khung: tâm + zoom hiện tại thành khung mặc định của bản đồ (ghi CSDL).

**Mặt bằng** (`DigitalMapControl`)
- Góc trên phải: cột nút **+**, **−**, **về khung**, **kéo giãn** (Uniform ↔ Fill); dưới là nhãn `100%`.
- Lăn = **15 %** mỗi nấc quanh con trỏ; kéo = dời; tới camera = bay mượt + vòng đỏ nháy.

## 3. Client CMS hiện tại khác gì — và sẽ làm gì

| # | Hạng mục | Client hiện tại | Sẽ làm (theo VMSPro) |
|---|---|---|---|
| K1 | Thanh công cụ | Thanh ngang trên bản đồ: lên cha, đường dẫn chữ, số báo động, Tự chuyển, Nhãn, ô tìm, −, +, vừa khung | Bỏ thanh ngang. Breadcrumb bấm được (+ nút lên cha) trên cùng; nút **nổi** như VMSPro (mục 2). Số báo động, Tự chuyển, Nhãn: đưa vào breadcrumb bên phải (VMSPro không có — xem Q3) |
| K2 | Ô tìm | Ô trên thanh công cụ, tìm mục cục bộ (05b) | Ô **nổi góc trên trái** như VMSPro. Tìm **mục trên bản đồ trước**; GIS không thấy mục thì tìm **địa điểm Nominatim** (Q4) |
| K3 | Lăn chuột GIS | 1 mức nguyên, giữ điểm dưới con trỏ | **0,5 mức** (zoom lẻ — GMap phóng ảnh ô) |
| K4 | Kéo GIS | Control tự xử lý, tắt kéo của GMap | Dùng kéo của GMap (`CanDragMap`); bộ vẽ bám vị trí GMap sau mỗi lần dời |
| K5 | Lăn mặt bằng | 20 % / nấc | **15 %** / nấc |
| K6 | Tới điểm | Nhảy tức thì, zoom ≥ 16, nháy biểu tượng báo động | **Bay mượt 1,2 s**, zoom ≥ **17**, thêm **vòng đỏ 46 px nháy 3 nhịp** (cả GIS và mặt bằng) |
| K7 | Gom cụm | Ô theo mặc định `MapClusters` (giống Server UI) | Ô **70 px** (tham số có sẵn của `MapClusters` — không sửa `MapView`) |
| K8 | Nút vị trí | "Vừa khung" = về khung mặc định | **Hai trạng thái**: về khung đã lưu ↔ vừa mọi điểm (không có khung lưu ⇒ vừa mọi điểm; không có điểm ⇒ Việt Nam zoom 6). Giải quyết luôn "nút vị trí ba trạng thái" còn treo ở GIS-03 / GIS-05 |
| K9 | Nhãn zoom | Không có | `Zoom: 12` (GIS) / `100%` (mặt bằng) |
| K10 | Gợi ý thao tác | Không có | Dòng gợi ý mờ dần sau 5 s (GIS) |
| K11 | Huy hiệu số camera | Không có | Có (đếm mục camera trên bản đồ đang xem) |
| K12 | Bản đồ con chưa đặt | Không hiện | Khung nổi góc dưới trái: bản đồ con **không có mục liên kết** trên bản đồ đang xem; bấm đúp mở. **Không** kéo để đặt (client không sửa bản đồ) |
| K13 | Kéo giãn ảnh mặt bằng | Không có | Nút Uniform ↔ Fill (Q5) |
| K14 | Nhà cung cấp nền | Chỉ Map Server (`vms-dark` / `vms-bright`) | Google ×4, OSM, Map Server; **theo từng bản đồ** (Q1); combo + nút bánh răng; rơi về Google |
| K15 | Địa chỉ / kiểu Map Server | Tab "Bản đồ" của hộp Cài đặt (05b) | Hộp **"Bản đồ Offline"** mở bằng nút cờ lê trên bản đồ (địa chỉ, nút Thử, kiểu sáng / tối), vẫn lưu theo máy. Tab trong Cài đặt: Q6 |
| K16 | Tải trước / offline | Không | Có, chỉ khi nhà cung cấp là Internet |
| K17 | Lưu khung mặc định | Không (client chỉ xem) | Có — cần API ghi + quyền (mục 4, Q2) |
| K18 | Ctrl + kéo chọn vùng | Ctrl + bấm = chép toạ độ (05b) | Ctrl + kéo = khung chọn; Ctrl + bấm (không kéo) vẫn chép toạ độ. **Chọn xong làm gì: Q7** |
| K19 | Thanh toạ độ (05b) | Góc dưới trái | VMSPro không có. Q6 |
| K20 | Cây bản đồ | Cột trái trong tab Bản đồ | Giữ (VMSPro đặt cây ở cột trái cửa sổ chính khi ở chế độ Map — bố cục màn trực ban CMS khác, không đổi) |

**Không làm** (giữ như hiện tại hoặc để sau): vẽ ghim kiểu VMSPro / `GMapMarker` (C1); popup video, PTZ, gửi lên màn hình, giám sát theo tuyến (C3 — CMS chưa
có luồng video); điều khiển đầu ra từ bản đồ (V16); sửa / đặt mục trên client; màu IO kiểu VMSPro (V15 — giữ bảng trạng thái CMS); vị trí camera GIS theo camera (V14).

## 4. Phần phải làm ngoài client

- **Nhà cung cấp theo bản đồ (Q1 = theo bản đồ)**: cột mới trong `GeoMaps` (migration Up / Down), Core `GeoView` (`Maps/Model/GeoMap.cs`) thêm khoá nhà cung cấp (kiểm hợp lệ),
  Server UI chọn được nhà cung cấp khi sửa bản đồ GIS (để hai bên thấy cùng nền), hợp đồng `MapGeoViewDto.Provider`.
  Server UI hiện **chỉ** dùng Map Server — có cho Server UI hiện cả Google / OSM không: Q1.
- **Lưu khung mặc định từ client**: hợp đồng `IMapApi.SaveGeoViewAsync(mapId, revision, lat, lon, zoom)` + quyền (vd `MapGeoView`, chỉ người có quyền sửa bản đồ).
  Client hiện **chưa có API bản đồ thật** (`UnsupportedMapApi`; chỉ dữ liệu mẫu) ⇒ đợt này: hợp đồng + dữ liệu mẫu + nút ẩn khi không có quyền;
  phần Server làm cùng phiếu API bản đồ của Client Gateway (chưa có phiếu).
- Không đụng `CmsAlarmNext.MapView` (gom cụm 70 px, vòng đỏ vẽ ở client).

## 5. Chia phiếu (đề xuất, làm tuần tự — cùng sửa `OperatorMapView` / `GeoMapView`)

| Phiếu | Nội dung | Phạm vi |
|---|---|---|
| **VMC-1** Bố cục + thao tác | K1–K13, K18 (khung chọn, hành động theo Q7), K19 | Client (Desktop, Presentation), resx, test |
| **VMC-2** Nhà cung cấp nền | K14, K15, K16, tìm Nominatim (K2) | Client + (nếu Q1 = theo bản đồ) Core / Infrastructure migration / Server UI / hợp đồng |
| **VMC-3** Lưu khung mặc định | K17 | Hợp đồng + dữ liệu mẫu + quyền; Server khi có API bản đồ |

Mỗi phiếu: test Presentation / Desktop, ảnh harness (không mở cửa sổ thật), chủ dự án xem F5, Codex review.

## 6. Rủi ro / bẫy

- **Zoom lẻ (K3)**: bộ vẽ đang bám điểm ảnh GMap ở zoom nguyên (`PixelAligned`). Zoom lẻ GMap phóng ảnh ô bằng `ScaleTransform` — phải tính lại khung nhìn bộ vẽ theo cùng
  phép phóng, có test khớp điểm ảnh như 05a. Ô ở zoom lẻ hơi mờ (VMSPro cũng vậy).
- **Kéo của GMap (K4)**: GMap tự dời trong luồng chuột của nó; bộ vẽ phải theo sự kiện `OnPositionChanged`, không lệch một khung hình. Kéo trên mục vẫn phải là
  "bấm mục" khi không di chuyển.
- **Google / OSM**: GMap dùng URL Google không chính thức; Google có thể chặn / đổi bất kỳ lúc nào ⇒ nền trắng — vẫn dùng dải báo `TileHealth` hiện có.
  OSM tile policy cấm tải hàng loạt ⇒ **tải trước** với OSM có thể bị chặn (VMSPro vẫn cho) — Q8. Máy trạm không có Internet ⇒ Google / OSM luôn lỗi.
- Bộ đệm: Google / OSM ghi vào cùng tệp SQLite `MapCache\Desktop` (provider khác GUID ⇒ không lẫn ô); "Xoá bộ đệm nền" xoá cả.
- Nominatim: giới hạn 1 yêu cầu / giây, bắt buộc User-Agent riêng — dùng tên chung của sản phẩm, không ghi thông tin người dùng.
- Bay mượt khi đang có nhiều báo động liên tiếp: lần nhảy mới huỷ hoạt ảnh cũ (VMSPro `StopFocusAnimation`).

## 7. Câu hỏi cần chủ dự án trả lời trước khi làm

| # | Câu hỏi | Đề xuất |
|---|---|---|
| Q1 | Nhà cung cấp nền lưu **theo từng bản đồ** (như VMSPro — cần migration + Server UI) hay **theo máy** (chỉ client, nhanh)? Server UI có thêm Google / OSM không? | Theo bản đồ như VMSPro; Server UI cũng chọn được (cùng nền hai bên) |
| Q2 | Ai được "Lưu khung mặc định" từ client? | Chỉ người có quyền sửa bản đồ; người khác không thấy nút |
| Q3 | Số báo động, "Tự chuyển", "Nhãn" (VMSPro không có) đặt đâu? | Bên phải thanh breadcrumb |
| Q4 | Ô tìm: chỉ Nominatim như VMSPro, hay mục trên bản đồ trước rồi Nominatim? | Mục trước, rồi Nominatim (chỉ GIS) |
| Q5 | Nút kéo giãn ảnh mặt bằng (Fill làm méo ảnh và vị trí mục theo ảnh) — lấy không? | Lấy (như VMSPro), mặc định Uniform, nhớ theo máy |
| Q6 | Thanh toạ độ + Ctrl + bấm chép (05b) và tab "Bản đồ" trong Cài đặt (VMSPro không có) — bỏ hay giữ? | Giữ thanh toạ độ (nhỏ, có ích khi trực); bỏ tab Cài đặt, chuyển sang hộp "Bản đồ Offline" (nút cờ lê) + nút "Xoá bộ đệm" trong hộp đó |
| Q7 | Ctrl + kéo chọn vùng xong thì làm gì? (VMSPro mở video các camera — CMS chưa có video) | Hiện danh sách mục trong vùng (tên, trạng thái), bấm một dòng = bay tới mục đó |
| Q8 | Cho "Tải trước" với OSM (trái tile policy của OSM) không? | Chỉ cho với Google; OSM ẩn nút tải trước |
