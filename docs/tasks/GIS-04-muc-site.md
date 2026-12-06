# GIS-04 — Mục Site trên bản đồ GIS

Trạng thái: **đã commit** — chờ chủ dự án xem F5, chạy test PostgreSQL; Codex review
Loại: Lõi + CSDL + MapView + Server UI
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-ban-do-gis.md` (đã duyệt 2026-12-05) — Q3, mục 4.2, 4.4; phiếu `MAP-07-huong-camera.md`.

## Bối cảnh
Kế hoạch GIS mục 4.4: trên GIS đặt được **site** như một mục — icon site, trạng thái gộp từ thiết bị / báo động của site, huy hiệu ARM, bấm đúp mở mặt bằng của site.
Thứ tự đã duyệt: … → MAP-07 (`c8dc85f`) → **GIS-04** → TB-09.

## Chủ dự án chốt thêm (2026-12-06)
- Site có thiết bị mất kết nối hiện **xám nét đứt** như mọi mục mất kết nối (kế hoạch ghi "cam" — cam đang là "đầu ra đang bật").
- Mục Site **chỉ đặt trên bản đồ GIS**.

## Yêu cầu / tiêu chí nghiệm thu
1. Lõi:
   - `MapObjectKind.Site` (`MapObject.Site(id)`, số 0). Luật: site trên bản đồ mặt bằng ⇒ `SiteItemNotAllowed`.
   - `IMapObjectDirectory.FindSite` (tên site; chưa nạp ⇒ chưa rõ), `MapReferences.Site`; "Cần xem lại": site không còn ⇒ `ObjectMissing`.
   - `IMapLiveSource.FindSite` ⇒ `MapSiteLive`: thiết bị của site (chưa xoá, đang bật), số mất kết nối / chưa rõ, ARM (`MapArm`).
   - `MapStates.ForSite`: báo động đang giữ trên đầu vào thuộc site ⇒ báo động (đỏ nháy) kể cả khi danh mục chưa nạp; site không còn ⇒ đã xoá;
     có thiết bị mất kết nối ⇒ mất kết nối; có thiết bị chưa rõ ⇒ chưa rõ; site không có thiết bị ⇒ trống; còn lại bình thường.
   - `MapStateView`: số báo động của site; mục Site **không** cộng vào số đếm của bản đồ / cây (đầu vào của site có thể đã nằm trên mặt bằng con ⇒ đếm hai lần).
   - `MapCatalogState.IsSiteInUse` tính cả mục Site ⇒ site đang đặt trên bản đồ không xoá được (như khoá ngoại RESTRICT).
2. CSDL — migration `SiteItems` (Up / Down): `map_items` thêm `site_id uuid NULL`, khoá ngoại `fk_map_items_sites` → `sites` (RESTRICT), chỉ mục; CHECK
   `ck_map_items_object` thêm nhánh `kind = 'SIT'` (chỉ `site_id`), các nhánh cũ thêm `site_id IS NULL`; chỉ mục duy nhất `ux_map_items_object` thêm `site_id`.
   Down: xoá mục Site rồi trả CHECK / chỉ mục / cột như cũ. Lỗi khoá ngoại site ⇒ `ObjectNotFound`.
3. MapView: `SceneItemKind.Site`, icon "site"; `SceneItem.Arm` vẽ huy hiệu góc dưới trái: ARM (xanh, "A"), DISARM (xám, "D"), chưa rõ ("?"); số đếm = số báo động.
4. Server UI:
   - cảnh: tên site, trạng thái, số báo động, ARM; tab "Chưa đặt lên bản đồ" của bản đồ GIS có các site (lọc theo site như mục khác);
   - bấm đúp mục Site ⇒ mở mặt bằng gốc của site (bản đồ mặt bằng của site, cha không thuộc site đó, thứ tự nhỏ nhất); không có ⇒ báo;
   - khung thông tin: loại, ARM, số thiết bị, nút "Mở bản đồ của site".
5. `--no-db`: vài site trên "Toàn quốc".
6. Chữ VI + EN; test lõi, MapView, Server UI. Test PostgreSQL (migration Up / Down, CHECK, RESTRICT) — chủ dự án chạy.

## Không làm (phiếu khác nếu cần)
- Nhảy báo động sang mục Site khi đầu vào không nằm trên bản đồ nào (kế hoạch: nhảy tới bản đồ sâu nhất có đầu vào — giữ nguyên).
- Đặt toạ độ cho chính site (VMSPro lấy toạ độ camera): vị trí lưu theo từng bản đồ như mục khác.

## Được sửa
- Lõi `src/Server/CmsAlarmNext.Core/Maps/` (Model, Ports, UseCases)
- CSDL `src/Server/CmsAlarmNext.Infrastructure/Maps/MapEntities.cs`, `EfMapStore.cs`, `Migrations/<mới>_SiteItems*.cs`, snapshot
- Server `src/Server/CmsAlarmNext.Server/Maps/MapDirectories.cs`, `MapCatalogs.cs`, `Demo/DemoEnvironment.cs`, `Demo/DemoMaps.cs`
- MapView `Scene.cs`, `IconShapes.cs`, `MapPainter.cs`, `MapStyle.cs`
- Server UI `Maps/MapSceneBuilder.cs`, `Maps/MapEditBridge.cs`, `Pages/MapPage.cs`, `Localization/MapFormat.cs`, resx (chỉ thêm khoá)
- Test các project tương ứng (fake `IMapObjectDirectory` / `IMapLiveSource`); `docs/tasks/GIS-04-muc-site.md`, `tiendotrienkhai.md`

## Không được
- Chạy migration trên CSDL của chủ dự án; chạy test PostgreSQL; commit khi chưa được yêu cầu; push.

## Bẫy liên quan
- Gotcha 5 (`--artifacts-path`), Gotcha 6 (CRLF); migration sinh bằng `dotnet ef`, Down phải xoá mục `SIT` trước khi đặt lại CHECK.
- Thêm thành viên vào `IMapObjectDirectory` / `IMapLiveSource` ⇒ sửa mọi fake trong test.
- "Không rõ" không phải "không": ARM chưa nạp ⇒ "?", không hiện DISARM; danh mục chưa nạp ⇒ "?" nhưng báo động vẫn đỏ.

## Tự kiểm
- `dotnet build CmsAlarmNext.sln --artifacts-path <tạm>` 0 cảnh báo; `dotnet test` (trừ test PostgreSQL).
- Ảnh harness (`CMS_UI_PREVIEW_DIR`): "Toàn quốc" có site (bình thường, báo động, ARM / DISARM).

## Kết quả — người triển khai ghi

Claude, 2026-12-06. Commit "GIS-04: …" trên `main` (hash: `git log --grep GIS-04`).

- Lõi: `MapObjectKind.Site`, `MapIssue.SiteItemNotAllowed` (luật `MapRules`), `MapSiteInfo` + `MapReferences.Site`, `MapSiteLive` / `MapArm`,
  `MapStates.ForSite`, `MapStateView.SiteAlarms` / `SiteArm` / `SiteDevices` (mục Site không vào số đếm bản đồ / cây), `MapCatalogState.IsSiteInUse` tính mục Site.
- CSDL: migration `20261206075948_SiteItems` — cột `site_id`, `fk_map_items_sites` (RESTRICT), `ix_map_items_site_id`, CHECK nhánh `SIT`, chỉ mục duy nhất thêm `site_id`;
  Down xoá mục `SIT` trước. Lỗi khoá ngoại site ⇒ `ObjectNotFound`; xoá site đang đặt ⇒ `SiteNotEmpty` (đường cũ của `EfDeviceStore`).
- Server: `MapObjectDirectory.FindSite`, `MapLiveSource.FindSite` (thiết bị chưa xoá + đang bật của site, đếm mất kết nối / chưa rõ, ARM từ `ArmControlService`);
  `--no-db`: 3 site trên "Toàn quốc" (Hải Phòng — site của "Toà A", Nha Trang, Cần Thơ).
- MapView: icon `site`, `SceneArm` + huy hiệu góc dưới trái (`MapStyle.Arm`: A xanh / D xám / ? ), số báo động dùng huy hiệu số sẵn có.
- Server UI: cảnh (tên, trạng thái, số, ARM), "Chưa đặt" có site khi bản đồ là GIS, nhấp đúp / nút "Mở mặt bằng" ⇒ mặt bằng nông nhất của site
  (`MapPage.SiteRootMap`; không có ⇒ báo `Map_SiteNoFloor`), khung thông tin: ARM, số thiết bị, số đang báo. Thanh trạng thái khi sửa không đếm mục Site.
- Khoá mới VI + EN: `MapKind_Site`, `MapIssue_SiteItemNotAllowed`, `Map_OpenSiteMap`, `Map_SiteNoFloor`.
- Test mới: lõi (ForSite, luật GIS, cảnh báo site thiếu, `IsSiteInUse`, đếm), MapView (huy hiệu ARM, icon), Infrastructure (round-trip, CHECK, FK; PostgreSQL:
  CHECK trộn cột, RESTRICT, Down), Server UI (cảnh, "Chưa đặt", `SiteRootMap`, mở mặt bằng, harness ảnh `gis04-*`).
  Sửa test cũ: `CameraStoreTests` migration cuối `_SiteItems`; `DatabaseTests` danh sách chạy lại thêm `_SiteItems`; số icon 17.
- `MapLiveSource`: danh sách site dựng lười (chỉ khi có mục Site cần vẽ), ARM chụp cùng lúc với nhãn phiên bản.
- Sửa test chập chờn có sẵn `GeoMapPageTests.Layout_on_a_geo_map…` (chọn nhầm đầu vào đã nằm ở điểm đích); `LocalOnlyServerTests` gỡ mục Site trước khi xoá site.
- Tự kiểm: build 0 cảnh báo; Core 649, MapView 121, Infrastructure 318, DeviceGateway 63, Desktop.Presentation 117, Server.Ui 798 / 799 —
  `StatTileTests.Wide_row_keeps_captions…` hỏng cả trên `c8dc85f` (không do phiếu này). Ảnh `gis04-geo-*`, `gis04-geo-alarm-info-*` (VI / EN) đạt.
- Chưa kiểm: test PostgreSQL (chủ dự án chạy), F5 trên cửa sổ thật, ARM từ CSDL thật.

## Kiểm tra — người kiểm tra ghi
