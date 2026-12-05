# GIS-02 — Lưu bản đồ GIS: migration `GeoMaps`, cấu hình Map Server, nơi lưu EF / bộ nhớ — 2026-12-05

Trạng thái: **Xong mã 2026-12-05, đã commit** (mã commit ở tiendotrienkhai.md mục 5) — chờ chủ dự án chạy test PostgreSQL; sau đó Codex review (nhóm Bản đồ)
Loại: CSDL + nơi lưu + lõi (chưa có giao diện)
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-ban-do-gis.md` (đã duyệt 2026-12-05) mục 4.2, 5; phiếu `GIS-01-loi-gis.md`.

## Bối cảnh
GIS-01 (`4889bd4`) thêm `MapKind`, `GeoView` vào lõi nhưng nơi lưu EF chưa lưu. Phiếu này lưu bản đồ GIS và địa chỉ Map Server mặc định (`map_settings`).
Chủ dự án giao "Commit rồi làm GIS-02" 2026-12-05.

## Yêu cầu / tiêu chí nghiệm thu
1. Migration `GeoMaps` (EF sinh, có Up / Down):
   - `ck_maps_kind`: `kind IN ('floor', 'geo')`;
   - cột `geo_lat`, `geo_lon`, `geo_zoom` (`double precision`), `geo_max_zoom` (`integer`), NULL được;
   - CHECK `ck_maps_geo`: mặt bằng thì bốn cột NULL; GIS thì đủ bốn cột, `image_id` NULL, vĩ độ ±85,0511…°, kinh độ ±180°, zoom tối đa 2–20, 2 ≤ zoom ≤ zoom tối đa;
   - bảng `map_settings` một dòng (`id = 1`): `tile_base_url varchar(500)`, `revision ≥ 1`, `updated_at timestamptz`;
   - Down: bản đồ con của bản đồ GIS về gốc, xoá bản đồ GIS (mục và liên kết mất theo), bỏ cột, trả CHECK cũ, bỏ `map_settings` — **mất dữ liệu GIS**.
2. `EfMapStore` đọc / ghi `kind` và khung GIS; mã `kind` lạ vẫn báo lỗi, không đoán. Đọc / ghi `map_settings` trong cùng giao dịch với danh mục bản đồ,
   kiểm `revision` (nơi khác đã sửa ⇒ `ModifiedElsewhere`).
3. Lõi: cấu hình nền GIS thuộc danh mục bản đồ (`MapCatalogState.Geo`, quyền `map.edit`, ghi nhật ký):
   - `MapGeoSettings(TileBaseUrl, Revision)`; chưa lưu lần nào = địa chỉ trống, revision 0 (= "chưa cấu hình", giao diện GIS-03 gợi ý `http://localhost:15020`);
   - địa chỉ: trống, hoặc URL tuyệt đối `http` / `https`, không có tài khoản / mật khẩu, query, fragment; ≤ 500 ký tự; cắt khoảng trắng và `/` cuối;
   - `MapCatalogService.SaveGeoSettingsAsync(expectedRevision, url, actor)`; mã lỗi mới có chữ VI + EN.
4. `MemoryMapStore` (chế độ `--no-db`) làm đúng như CSDL (kiểm revision cấu hình).
5. Test không cần PostgreSQL: đổi dòng ↔ bản đồ GIS, CHECK khớp giới hạn lõi, luật địa chỉ, dịch vụ, bộ nhớ. Test PostgreSQL thật (chủ dự án chạy): lưu / đọc GIS,
   CSDL từ chối giá trị ngoài giới hạn, cấu hình hai nơi cùng sửa.

## Được sửa — CHỈ các tệp này
- Core: `Maps/Model/GeoMap.cs`, `MapCatalogState.cs`, `MapProblems.cs`; `Maps/UseCases/MapCatalogService.cs`
- Infrastructure: `Maps/MapEntities.cs`, `Maps/EfMapStore.cs`, `Database/CmsDbContext.cs` (DbSet), `Migrations/<mới>_GeoMaps.cs` + `.Designer.cs`, `CmsDbContextModelSnapshot.cs`
- Server: `Maps/MemoryMapStore.cs`
- `src/Server/CmsAlarmNext.Server.Ui/Resources/Strings.resx`, `Strings.en-US.resx` — chỉ thêm khoá mới
- Test: `tests/CmsAlarmNext.Core.Tests/GeoMapTests.cs`, `tests/CmsAlarmNext.Infrastructure.Tests/MapStoreTests.cs`, `GeoMapStoreTests.cs` (mới),
  `tests/CmsAlarmNext.Server.Ui.Tests/MapCatalogsTests.cs` (nếu cần cho bộ nhớ)
- Bổ sung khi làm (test kéo theo): `tests/CmsAlarmNext.Core.Tests/MapFakes.cs` (nơi lưu giả giữ cấu hình GIS), `tests/CmsAlarmNext.Infrastructure.Tests/CameraStoreTests.cs`
  (`Migrations_match_the_model`: migration cuối nay là `_GeoMaps`)
- `docs/tasks/GIS-02-luu-gis.md`, `tiendotrienkhai.md`

## Không được
- Chạy migration / test trên CSDL thật hay CSDL của chủ dự án; giao diện (GIS-03); gói GMap; commit khi chưa được yêu cầu; push.

## Bẫy liên quan
- Gotcha 5 (`--artifacts-path`), Gotcha 6 (CRLF; tệp EF sinh ra phải đổi CRLF).
- CHECK với cột NULL ra NULL thì cho qua ⇒ viết rõ `IS NULL` / `IS NOT NULL`.
- `NaN` trong `double precision`: PostgreSQL coi NaN lớn hơn mọi số ⇒ `BETWEEN` chặn được NaN.

## Tự kiểm
- `dotnet build CmsAlarmNext.sln --artifacts-path <tạm>` 0 cảnh báo; `dotnet test` Core, Infrastructure, Server.Ui (test PostgreSQL tự bỏ qua khi không đặt biến).
- `dotnet ef migrations script` xem SQL Up / Down.

## Kết quả — người triển khai ghi

Claude, 2026-12-05, nhánh `main`, chủ dự án yêu cầu commit 2026-12-05 (GIS-01 `4889bd4`).

- Đã làm theo yêu cầu 1–5:
  - Migration `20261205161737_GeoMaps` (EF sinh): `ck_maps_kind`, 4 cột `geo_*`, `ck_maps_geo`, bảng `map_settings` (`ck_map_settings_single`, `ck_map_settings_revision`).
    Down thêm tay: mặt bằng con của bản đồ GIS về gốc, xoá bản đồ GIS từ lá lên (vòng `DO $$ … $$`, vì khoá ngoại cha RESTRICT), rồi bỏ cột / bảng.
  - `EfMapStore`: đọc / ghi `kind` + khung GIS (mã lạ hoặc GIS thiếu khung ⇒ báo lỗi); `map_settings` trong cùng giao dịch — lần đầu `INSERT … ON CONFLICT DO NOTHING`,
    sau đó `UPDATE … WHERE revision = cũ`; 0 dòng ⇒ `ModifiedElsewhere`. Sửa bản đồ không ghi đè cột `kind`.
  - Lõi: `MapGeoSettings` (chưa lưu = trống, revision 0; gợi ý `SuggestedUrl`), `MapCatalogState.Geo`, `MapChangeSet.GeoChanged`,
    `MapCatalogService.SaveGeoSettingsAsync` (quyền `map.edit`, nhật ký `map_settings_updated`); mã `TileUrlInvalid`, trường `TileServer` có chữ VI + EN.
  - `MemoryMapStore` kiểm revision cấu hình như CSDL.
- Đã kiểm: `dotnet build CmsAlarmNext.sln --artifacts-path <tạm>` 0 cảnh báo; test Core 637 (+14), Infrastructure 304 (+16, gồm test PostgreSQL tự bỏ qua),
  MapView 107, Server.Ui 744 (+1), Desktop.Presentation 117, DeviceGateway 63 — đạt hết. `dotnet ef migrations script GeoMaps ArmStates` xem SQL Down đúng thứ tự.
- Chưa kiểm / lý do: test PostgreSQL thật (`Geo_maps_and_the_map_server_address_round_trip_with_audit`, `Database_refuses_geo_values_outside_the_limits`,
  `Database_keeps_geo_maps_imageless_and_a_single_settings_row`, `Migrating_down_removes_geo_maps_and_keeps_their_floor_children`) — **chủ dự án chạy**
  với `CMSNEXT_TEST_DB` (CSDL `cmsnext_test_*`, bị xoá sạch). Chưa áp migration lên CSDL `cmsnext` của chủ dự án (Server tự migrate khi khởi động — chủ dự án quyết).

## Kiểm tra — người kiểm tra ghi
