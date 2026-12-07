# VMC-2 — Nguồn nền GIS theo VMSPro.Client (Google / OSM / Map Server, tải trước, offline, tìm địa điểm) — 2026-12-07
Trạng thái: Đang làm
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`; `docs/Ke-hoach-ban-do-client-vmspro.md` (đã duyệt, Q1–Q8 theo đề xuất) mục 2 (GIS), 3 (K2, K14–K16), 4, 6; phiếu `VMC-1`, `GIS-03`, `GIS-05`.
Mã VMSPro (chỉ đọc): `VMS.Client/Helpers/GisMapProviderHelper.cs`, `Controls/GisMapControl.xaml(.cs)`.

## Bối cảnh
Chủ dự án yêu cầu 2026-12-07: "bổ sung các tuỳ chọn bản đồ GIS giống VMS client, **không ưu tiên dùng Map Server**", chọn làm cả phần client (2a) và phần lưu theo
bản đồ (2b). Trước phiếu này client và Server UI chỉ dùng Map Server; chưa có địa chỉ thì nền trống.

## Yêu cầu / tiêu chí nghiệm thu
**2b — nền theo từng bản đồ (Core / CSDL / Server UI / hợp đồng)**
1. Nền của bản đồ GIS: Google Map, Google Satellite, Google Hybrid, Google Terrain, OpenStreetMap, Bản đồ Offline (Map Server). Không có Bing / ArcGIS (chủ quyền
   Hoàng Sa, Trường Sa — như VMSPro). **Mặc định Google Map** (bản đồ mới và bản đồ GIS đã có khi chạy migration).
2. Core: `GeoBasemap`, `MapDraft.Basemap` (GIS bắt buộc, mặt bằng null), kiểm hợp lệ, đổi nền tính là đổi khung (`MapField.View`).
3. CSDL: cột `maps.geo_basemap` (migration `GeoBasemaps`, Up / Down, CHECK theo loại bản đồ). Nơi lưu EF và bộ nhớ.
4. Server UI: hộp sửa bản đồ GIS có ô chọn "Nền bản đồ"; trang Bản đồ vẽ đúng nền của bản đồ đang mở; chọn Map Server mà chưa có địa chỉ ⇒ dùng Google.
   Ghi công theo nguồn (© Google / © OpenStreetMap contributors). Dải "nền lỗi" nói tên nguồn.
5. Hợp đồng client: `MapGeoViewDto.Basemap` (khoá chữ; lạ / thiếu ⇒ Google). Dữ liệu mẫu có bản đồ dùng nền khác nhau.

**2a — client WPF**
6. Nút **bánh răng** trong cột nút GIS: hiện / ẩn ô chọn nền (cạnh ô tìm). Chọn nền trên client **lưu theo máy cho từng bản đồ** (client chưa có quyền ghi
   bản đồ — VMC-3); thứ tự dùng: chọn của máy → nền của bản đồ → Google. Chọn lại đúng nền của bản đồ ⇒ bỏ ghi đè.
7. Nút **cờ lê** (khi đang dùng Map Server và ô chọn nền đang hiện) mở hộp **"Bản đồ Offline"**: địa chỉ Map Server của máy (trống = theo Server), nút Thử,
   kiểu sáng / tối, Xoá bộ đệm nền. Bỏ tab "Bản đồ" của hộp Cài đặt (Q6).
8. Nút **Tải trước**: ô của vùng đang xem từ zoom hiện tại tới +3 (tối đa 3000 ô; quá thì báo, không tải), chạy nền, báo kết quả; chỉ với Google (Q8 — OSM cấm tải hàng loạt).
9. Nút **Offline**: chỉ dùng bộ đệm (bấm lại để về tải mạng). Ẩn với Map Server; chuyển sang Map Server khi đang offline ⇒ tự về tải mạng.
10. Ô tìm: tìm mục trên bản đồ trước (như cũ); bản đồ GIS không có mục khớp ⇒ tìm địa điểm qua Nominatim (Q4), bay tới zoom ≥ 14. Tối đa 1 yêu cầu / giây,
    User-Agent tên sản phẩm (không thông tin người dùng), hết giờ 10 s; lỗi / không thấy ⇒ thông báo.
11. Chữ mới VI + EN (resx client, resx Server UI).

## Được sửa — CHỈ các tệp này
- Core: `src/Server/CmsAlarmNext.Core/Maps/Model/GeoMap.cs`, `MapDraft.cs`, `MapRules.cs` (+ `MapIssue` / thông báo lỗi nếu cần)
- Infrastructure: `Maps/MapEntities.cs`, `Maps/EfMapStore.cs`, nơi lưu bộ nhớ bản đồ, `Migrations/*GeoBasemaps*`, `CmsDbContextModelSnapshot.cs`
- Server UI: `Maps/GeoTiles.cs`, `Maps/MapCanvas.cs`, `Pages/MapPage.cs`, `Pages/MapDialogs.cs`, `Resources/Strings*.resx`
- Server: `Demo/DemoMaps.cs` (nếu cần nền mẫu)
- Client: `Client.Sdk/Contracts/MapContracts.cs`, `Client.Sdk.Fake/SampleMaps.cs`; `Desktop/Maps/*`, `Desktop/Views/Operator/OperatorMapView.xaml(.cs)`,
  `Desktop/Views/SettingsWindow.xaml(.cs)`, `Desktop/Views/` (hộp mới Bản đồ Offline), `Desktop/App.xaml.cs`, `Desktop/Resources/Strings*.resx`;
  `Desktop.Presentation/Operator/Maps/*`, `Preferences.cs`, `Settings/*`
- Test: `tests/CmsAlarmNext.Core.Tests`, `Infrastructure.Tests`, `Server.Ui.Tests`, `Desktop.Presentation.Tests`, `Desktop.Tests` (tệp bản đồ / cài đặt)
- Tài liệu: phiếu này, `docs/Ke-hoach-ban-do-client-vmspro.md` (trạng thái), `docs/README.md`, `tiendotrienkhai.md`

## Không được
- Sửa `CmsAlarmNext.MapView`; thêm gói; gọi mạng thật trong test; chạy migration trên CSDL thật; commit khi chưa được yêu cầu; push.
- Sửa tệp TQ-01b đang chưa commit (`Views/Dashboard/*`, `OperatorView.xaml`, `OperatorViewModel.cs`).

## Bẫy liên quan
- `GMaps.Instance.Mode` dùng chung cả tiến trình: offline chỉ đặt ở client (một control GIS); Server UI luôn `ServerAndCache`.
- Provider GMap tự đăng ký theo `Id` khi tạo — lớp bọc Google / OSM có `Id` hằng riêng (đếm lỗi ô cho dải báo).
- Ô Google / OSM cùng tệp bộ đệm SQLite (khác `DbId` ⇒ không lẫn). "Xoá bộ đệm" xoá hết.
- URL Google không chính thức, có thể bị chặn; máy không có Internet ⇒ dải báo lỗi nền (không chặn trực ban).
- Gotcha 5 (`--artifacts-path`), Gotcha 6 (CRLF).

## Tự kiểm
- `dotnet build CmsAlarmNext.sln --artifacts-path <tạm>` 0 cảnh báo; test Core, Infrastructure (bộ nhớ), Server.Ui, Desktop.Presentation, Desktop; khoá resx VI / EN bằng nhau.
- Chưa kiểm được (ghi lại): migration trên PostgreSQL thật (test tích hợp `cmsnext_test_a` — chủ dự án chạy), tải ô Google / OSM thật, Nominatim thật.

## Kết quả — người triển khai ghi
Claude, 2026-12-07 — xong mã, **chưa commit** (chờ chủ dự án yêu cầu), chờ F5 + Codex review.

- 2b: `GeoBasemap` (Core), cột `maps.geo_basemap` + CHECK (migration `GeoBasemaps`, bản đồ GIS cũ ⇒ `google_map`), Server UI: ô "Nền bản đồ" trong hộp sửa bản đồ GIS,
  nền Google / OSM qua GMap (`InternetTileProvider`), Map Server chưa có địa chỉ ⇒ Google kèm ghi chú; ghi nguồn theo nền.
- Hợp đồng: `MapGeoViewDto.Basemap` + `MapBasemaps` (mã ổn định, mã lạ ⇒ Google).
- 2a (client WPF): bánh răng ⇒ ô chọn nền (lưu theo máy theo bản đồ, chọn lại nền của bản đồ ⇒ bỏ ghi đè); cờ lê (chỉ khi Map Server) ⇒ hộp "Bản đồ Offline"
  (địa chỉ, Thử, sáng / tối, xoá bộ đệm) thay tab "Bản đồ" của Cài đặt; tải trước Google vùng đang xem + 3 mức (tối đa 3000 ô); nút offline (CacheOnly);
  ô tìm: mục trước, không khớp trên GIS ⇒ Nominatim (1 yêu cầu / giây, User-Agent sản phẩm, hết giờ 10 s) rồi bay tới.
- Kiểm: `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test CmsAlarmNext.sln` đạt hết (Core 650, Infrastructure 329, MapView 121, DeviceGateway 63,
  Desktop.Presentation 236, Desktop 50, Server.Ui 801); khoá resx VI / EN khớp (client, Server UI).
- **Chưa kiểm:** test PostgreSQL của migration (`GeoBasemaps`, cả Down) trên `cmsnext_test_a`; tải ô Google / OSM thật, Nominatim thật, Map Server thật
  (test không gọi mạng); giao diện F5 (bánh răng, cờ lê, hộp Bản đồ Offline, tải trước, offline), DPI 150 %.
