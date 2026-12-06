# VMC-1 — Bản đồ client: bố cục và thao tác theo VMSPro.Client — 2026-12-06
Trạng thái: Xong mã — chủ dự án đã xem F5; chờ Codex review
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`; `docs/Ke-hoach-ban-do-client-vmspro.md` (đã duyệt 2026-12-06, Q1–Q8 theo đề xuất) mục 2, 3 (K1–K13, K18, K19), 6; phiếu `GIS-05`, `TB-10`.

## Bối cảnh
Chủ dự án yêu cầu bản đồ client "học hoàn toàn theo VMSPro.Client" — giao diện + thao tác, giữ bộ vẽ chung `MapView`. Phiếu này là phần client thuần,
không cần Server. Nguồn nền Google / OSM / tìm Nominatim / tải trước / offline (VMC-2) và lưu khung (VMC-3) làm sau.

## Yêu cầu / tiêu chí nghiệm thu
1. **Breadcrumb** trên cùng tab Bản đồ: nút lên cha + đường dẫn; mỗi cấp cha bấm được để mở. Bên phải: số báo động, "Tự chuyển", "Nhãn" (Q3). Bỏ thanh công cụ ngang cũ.
2. **Nút nổi góc trên phải** (32 × 32, cột dọc):
   - GIS: **+**, **−** (mỗi lần 0,5 mức), **vị trí** hai trạng thái (về khung mặc định ↔ vừa mọi điểm; icon đổi theo việc lần bấm sau sẽ làm), dưới là nhãn `Zoom: 12.5`.
   - Mặt bằng: **+**, **−**, **về khung**, **kéo giãn** (Q5: giữ tỉ lệ ↔ giãn đầy, nhớ theo máy), dưới là nhãn `100%`.
   - Huy hiệu số camera nổi bên trái cột nút.
3. **Ô tìm nổi góc trên trái** (thay ô trên thanh công cụ; vẫn tìm mục cục bộ như 05b — Nominatim ở VMC-2). Dải lỗi nền / thông báo nằm dưới ô tìm.
4. **Thao tác GIS**: lăn = 0,5 mức quanh con trỏ (zoom lẻ); khung nhìn bộ vẽ vẫn khớp điểm ảnh GMap ở zoom lẻ (test như 05a); kéo trái = dời (giữ cách control tự xử lý —
   cùng kết quả như kéo của GMap, không phá phép bám điểm ảnh); gom cụm ô 70 px.
5. **Tới một điểm** (báo động, tìm, chọn trong danh sách vùng): GIS **bay mượt 1,2 s** (ease-in-out cubic) tới zoom ≥ 17 (không quá zoom tối đa; còn chung cụm thì phóng tới mức tách,
   vẫn chung thì xoè); mặt bằng dời mượt 1 s. Có **vòng đỏ 46 px nháy 3 nhịp rồi đứng yên** quanh mục tới khi đổi bản đồ / tới điểm khác / bấm ra chỗ trống. Lần tới mới huỷ lần bay cũ.
6. **Mặt bằng**: lăn 15 % mỗi nấc quanh con trỏ.
7. **Gợi ý thao tác** đáy giữa bản đồ GIS ("Kéo để dời | Lăn để phóng | Ctrl + kéo để chọn vùng"), mờ dần sau 5 s mỗi lần mở bản đồ GIS.
8. **Bản đồ con chưa đặt**: khung nổi góc dưới trái liệt kê bản đồ con không có mục liên kết trên bản đồ đang xem; bấm đúp mở. Không kéo đặt (client không sửa bản đồ).
9. **Ctrl + kéo** (cả GIS và mặt bằng): khung chọn; kéo < 5 px thì là Ctrl + bấm (GIS: chép toạ độ như 05b). Thả ra ⇒ khung nổi liệt kê mục trong vùng (tên, trạng thái);
   bấm một dòng ⇒ tới mục đó (Q7); nút đóng. Không có mục ⇒ không mở khung.
10. Giữ thanh toạ độ GIS + Ctrl + bấm chép (Q6). Tab "Bản đồ" của hộp Cài đặt giữ tới VMC-2 (chuyển sang hộp "Bản đồ Offline").
11. Chữ mới VI + EN (`Strings*.resx`).

## Được sửa — CHỈ các tệp này
- `src/Clients/CmsAlarmNext.Desktop/Maps/GeoMapView.cs`, `Maps/FloorMapView.cs`, `Maps/` (tệp mới: hoạt ảnh bay / vòng đỏ nếu cần tách)
- `src/Clients/CmsAlarmNext.Desktop/Views/Operator/OperatorMapView.xaml(.cs)`, `Resources/Strings*.resx`
- `src/Clients/CmsAlarmNext.Desktop.Presentation/Operator/Maps/*`, `Preferences.cs` (tuỳ chọn kéo giãn)
- `tests/CmsAlarmNext.Desktop.Presentation.Tests/*`, `tests/CmsAlarmNext.Desktop.Tests/*`
- `docs/tasks/VMC-1-bo-cuc-thao-tac.md`, `docs/Ke-hoach-ban-do-client-vmspro.md` (trạng thái), `docs/README.md`, `tiendotrienkhai.md`

## Không được
- Sửa `CmsAlarmNext.MapView`, Core, Server, Server UI; thêm gói; gọi mạng trong test; commit khi chưa được yêu cầu; push.
- Vẽ ghim kiểu VMSPro / `GMapMarker` (C1); popup video / PTZ.

## Bẫy liên quan
- `Viewport` một tỉ lệ cho cả hai trục ⇒ "giãn đầy" làm bằng cách đặt kích thước ảnh của cảnh theo tỉ lệ khung (vị trí mục chuẩn hoá 0…1 nên vẫn đúng chỗ, biểu tượng không méo) — không sửa `MapView`.
- GMap zoom lẻ: ô ở mức nguyên phía dưới + phóng ảnh; phép bám điểm ảnh phải theo đúng cách GMap phóng — kiểm bằng `FromLatLngToLocal` ở zoom lẻ.
- Hoạt ảnh trong test: thời lượng bay đặt được (test đặt 0 ⇒ tới ngay) + một test chạy từng nhịp.
- Gotcha 5 (`--artifacts-path`), Gotcha 6 (CRLF). Ảnh harness không mở cửa sổ thật.

## Tự kiểm
- `dotnet build CmsAlarmNext.sln --artifacts-path <tạm>` 0 cảnh báo; test Presentation, Desktop; khoá resx VI / EN bằng nhau; ảnh harness VI (GIS, mặt bằng, khung chọn vùng).

## Kết quả — người triển khai ghi
Claude, 2026-12-06, nhánh `main`, commit "VMC-1: …" (chủ dự án đã xem F5).

- **GIS** (`GeoMapView`): zoom lẻ — `ScaleMode = ScaleUp` (GMap tải ô mức nguyên dưới rồi phóng 2^lẻ quanh giữa khung), `PixelAligned` bám điểm ảnh ở mức nguyên rồi giữ tâm,
  zoom lẻ; lăn / ± = 0,5 mức quanh con trỏ (lưới nửa mức); bay mượt 1,2 s ease-in-out cubic (`CompositionTarget.Rendering`) tới zoom ≥ 17 (`AlarmZoom` 16 → 17),
  tới nơi xoè cụm nếu cần rồi bật vòng đỏ 46 px (nháy 3 nhịp 1,6 → 1, rồi đứng; nằm ở dấu cụm khi mục bị gom); bay mới / người dùng dời, phóng ⇒ thôi bay;
  bấm chỗ trống / đổi bản đồ ⇒ thôi vòng. Nút vị trí hai trạng thái (khung mặc định ⇄ vừa mọi mục, lề 40, một mục ⇒ zoom 15). Ctrl + kéo chọn vùng
  (mục trong cụm vẫn tính), dưới 5 điểm = Ctrl + bấm chép toạ độ (thay `PreviewMouseLeftButtonDown` cũ). Ô cụm đã là 70 (`MapClusters.DefaultCellSize`) — không đổi.
- **Mặt bằng** (`FloorMapView`): lăn / ± 15 %; trượt mượt 1 s tới mục + vòng đỏ (lớp trên cùng riêng); `Stretch` kéo giãn đầy khung bằng kích thước ảnh theo tỉ lệ khung
  (không sửa `MapView`; đổi cỡ thì vừa khung lại); Ctrl + kéo chọn vùng.
- **Chung** (`Maps/MapOverlays.cs` mới): `MapSelection`, `FocusRing`, `MapEasing`, `GeoLocationState`, sự kiện chọn vùng / Ctrl + bấm.
- **Bố cục** (`OperatorMapView.xaml(.cs)`): thanh trên = đường dẫn bấm được (bỏ nút Lên + chữ đường dẫn) | số báo động, Tự chuyển, Nhãn; ô tìm nổi góc trên trái,
  các dải báo xếp dưới; cột nút nổi bên phải (+, −, GIS: vị trí; mặt bằng: vừa khung, kéo giãn) + nhãn mức phóng (`Zoom: 12.5` / `100%`) + huy hiệu số camera;
  ô kết quả chọn vùng (bấm / Enter một dòng ⇒ bay tới, nút Đóng); góc dưới trái: ô "Bản đồ con chưa đặt" (bấm đúp mở) trên thanh toạ độ; gợi ý thao tác hiện 5 s
  rồi mờ mỗi lần mở bản đồ GIS (mở mặt bằng thì tắt).
- **ViewModel**: `Breadcrumb` (`MapCrumb`), `OpenMapCommand`, `UnplacedChildren`, `CameraCount` / `CameraText`, `SelectedItems` + `ShowSelection` / `GoToItemCommand` /
  `CloseSelectionCommand` (đổi bản đồ thì đóng), `FloorStretch` (lưu `ClientPreferences.MapFloorStretch`). Resx +10 khoá VI / EN (`Map_CameraCount`, `Map_SelectionTitle`,
  `Map_SelectionNone`, `Map_LocationHome`, `Map_LocationFit`, `Map_Stretch`, `Map_ZoomLevel`, `Map_NavHint`, `Map_Unplaced`, `Map_UnplacedTip`).
- Tab "Bản đồ" của Cài đặt giữ nguyên (chuyển sang hộp "Bản đồ Offline" ở VMC-2, Q6).

Tự kiểm:
- `dotnet build CmsAlarmNext.sln --artifacts-path <tạm>`: 0 cảnh báo, 0 lỗi.
- Test: Desktop.Presentation 178 đạt (mới `MapBrowseTests` 5), Desktop 46 đạt (mới / sửa: zoom nửa mức, khớp điểm ảnh GMap ở zoom 6,5 / 9,5 / 12,5 / 16,5 —
  sai số ≤ 0,5·2^lẻ + 1 do `FromLatLngToLocal` làm tròn, bay từng nhịp + vòng đỏ, nút vị trí, chọn vùng GIS / mặt bằng, lăn 15 %, kéo giãn, bố cục nổi).
- Ảnh harness (không mở cửa sổ): `vmc1-gis-selection`, `vmc1-gis-focus`, `vmc1-floor`, `vmc1-floor-stretch`; ô thật Map Server `localhost:15020` (chỉ đọc ô):
  `vmc1-tiles-half-zoom` — điểm khớp nền ở zoom lẻ.

Chưa kiểm: xem trên cửa sổ thật (F5) — độ mượt khi bay / lăn, chuột thật Ctrl + kéo, độ nét ô ở zoom lẻ (phóng 1,41 lần); 150 % DPI.

## Kiểm tra — người kiểm tra ghi
