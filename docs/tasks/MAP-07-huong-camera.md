# MAP-07 — Hướng camera trên bản đồ (nón góc nhìn)

Trạng thái: **đã commit** (commit "MAP-07: …", 2026-12-06) — chờ chủ dự án xem F5, chạy test PostgreSQL; chờ Codex review
Loại: Lõi + CSDL + MapView + Server UI
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-ban-do-gis.md` (đã duyệt 2026-12-05) — V6, mục 3 (MAP-07), mục 5; phiếu `GIS-03-server-ui-gis.md`.

## Bối cảnh
Kế hoạch GIS (V6): camera trên bản đồ có **nón góc nhìn** (hướng + góc nhìn), cho cả mặt bằng và GIS; khi sửa xoay được. Thứ tự đã duyệt: … → GIS-03 (`d4ae072`, `1dad193`) → **MAP-07** → GIS-04.

## Yêu cầu / tiêu chí nghiệm thu
1. Lõi: `MapItem` thêm `MapCameraView? CameraView` (`Direction` 0–359°, theo chiều kim đồng hồ, 0 = hướng lên / phía bắc; `ViewAngle` 10–180°, mặc định 60). null = không vẽ nón.
   Luật: chỉ camera có hướng (`CameraViewNotAllowed`); ngoài dải ⇒ `CameraViewInvalid`. Không đổi gì với mục cũ (mặc định null).
2. CSDL — migration `CameraViews` (Up / Down): `map_items` thêm `direction smallint NULL`, `view_angle smallint NULL`; CHECK: cả hai NULL, hoặc `kind = 'CAM'` và
   `direction` 0–359, `view_angle` 10–180. Down: bỏ hai cột (mất hướng camera — ghi trong phiếu). Nơi lưu EF đọc / ghi hai cột; nơi lưu bộ nhớ không phải sửa (giữ cả `MapItem`).
3. MapView:
   - `SceneItem` mang hướng; bố cục tính nón (bán kính cố định theo màn hình ≈ 3,5 × cạnh icon, không đổi khi phóng — dùng được cả GIS), vùng vẽ lại gồm cả nón;
   - vẽ nón dưới mọi biểu tượng, màu trạng thái của camera (nửa trong suốt), nháy theo trạng thái; nón **không** nhận bấm (không che mục khác);
   - GIS gom cụm: camera trong cụm không vẽ nón.
4. Sửa bản đồ (Server UI, mặt bằng và GIS):
   - khung Thuộc tính: ô "Hướng nhìn" (bật / tắt), "Hướng (°)", "Góc nhìn (°)" — áp cho mọi camera đang chọn; chọn mục không phải camera thì tắt;
   - tay cầm xoay (chấm tròn ở đầu nón) khi chọn **một** camera có hướng: kéo ⇒ đổi hướng (làm tròn 1°, giữ Shift ⇒ bước 15°); một lần kéo = một bước hoàn tác.
5. `--no-db`: vài camera mẫu có hướng (mặt bằng và GIS "Toàn quốc").
6. Chữ VI + EN; test lõi, MapView, Server UI. Test PostgreSQL (migration Up / Down, đọc / ghi hai cột) — chủ dự án chạy.

**Lệch kế hoạch nhỏ:** kế hoạch ghi `view_angle` mặc định 60 kể cả khi không có hướng; phiếu này lưu **cả hai NULL** khi tắt nón (một trạng thái "không có nón",
CHECK đơn giản). Bật lại nón ⇒ góc nhìn về 60.

## Được sửa
- Lõi: `src/Server/CmsAlarmNext.Core/Maps/Model/MapItem.cs`, `MapRules.cs`, `MapProblems.cs`
- CSDL: `src/Server/CmsAlarmNext.Infrastructure/Maps/MapEntities.cs`, `EfMapStore.cs`, `Migrations/<mới>_CameraViews*.cs`, `Migrations/CmsDbContextModelSnapshot.cs`
- MapView: `src/Shared/CmsAlarmNext.MapView/Scene.cs`, `MapLayout.cs` (kể cả `ConeGeometry`), `MapPainter.cs`, `HitTester.cs`, `Editing/MapEditor.cs`
- Server UI: `Maps/MapSceneBuilder.cs`, `Maps/MapEditBridge.cs`, `Maps/MapEditInput.cs`, `Maps/MapCanvas.cs` (nếu cần), `Pages/MapEditPanel.cs`, resx (chỉ thêm khoá)
- Mẫu: `src/Server/CmsAlarmNext.Server/Demo/DemoMaps.cs`
- Test: `tests/CmsAlarmNext.Core.Tests/MapRulesTests.cs`, `tests/CmsAlarmNext.MapView.Tests/*`, `tests/CmsAlarmNext.Server.Ui.Tests/Map*`, test PostgreSQL bản đồ trong
  `tests/CmsAlarmNext.Infrastructure.Tests/` (chỉ thêm, chủ dự án chạy)
- `docs/tasks/MAP-07-huong-camera.md`, `tiendotrienkhai.md`

## Không được
- Chạy migration trên CSDL của chủ dự án; chạy test PostgreSQL; commit khi chưa được yêu cầu; push.
- Sửa resx khi Codex đang làm HT-03 (hiện HT-03 chưa giao).

## Bẫy liên quan
- Gotcha 5 (`--artifacts-path`), Gotcha 6 (CRLF). Migration sinh bằng `dotnet ef` (UTF-8 BOM, CRLF như migration trước).
- `MapItem` là record vị trí: thêm trường bằng thuộc tính `init` để không đổi mọi chỗ gọi constructor; `with` / so sánh bằng vẫn tính trường mới.
- GDI+ `FillPie`: góc tính từ trục X, theo chiều kim đồng hồ ⇒ góc vẽ = hướng − 90 − góc nhìn / 2.
- Vùng vẽ lại khi nháy phải gồm nón, nếu không nón để lại vệt.

## Tự kiểm
- `dotnet build CmsAlarmNext.sln --artifacts-path <tạm>` 0 cảnh báo; `dotnet test` (trừ test PostgreSQL).
- Ảnh harness (`CMS_UI_PREVIEW_DIR`): mặt bằng + GIS có nón, chế độ sửa có tay cầm xoay.

## Kết quả — người triển khai ghi
Claude, 2026-12-06 — commit "MAP-07: hướng camera trên bản đồ…" (nhánh `main`).
- Lõi: `MapCameraView` (Direction 0–359, ViewAngle 10–180, mặc định 60), `MapItem.CameraView` (init, mặc định null); luật `CameraViewNotAllowed`, `CameraViewInvalid`.
- CSDL: migration `20261206015331_CameraViews` (Up: `direction`, `view_angle` smallint NULL + `ck_map_items_camera_view`; Down: bỏ CHECK và hai cột — **mất hướng camera**).
  CHECK kiểm riêng `IS NOT NULL` (một cột NULL làm `BETWEEN` ra NULL, CHECK cho qua). `EfMapStore` đọc / ghi; bộ nhớ giữ nguyên `MapItem` (không sửa).
- MapView: `SceneCone`, `SceneItem.Cone`; `ItemLayout.ConeRadius` (= 3,5 × cạnh icon × DPI, không theo mức phóng), `ConeTip`, `Bounds` gồm cả nón + tay cầm;
  `ConeGeometry` (đầu nón, hướng từ điểm, góc vẽ `FillPie`, xoay làm tròn 1° / Shift bước 15°). Vẽ nón trước hàng rào / biểu tượng, alpha ≈ 70/255 màu pha nháy,
  viền 170/255. Nón không nhận bấm; `HitKind.Rotate` chỉ cho camera đang chọn (`selectedCone`), xét trước mọi thứ. Camera trong cụm GIS bị thay bằng dấu cụm ⇒ không nón.
- Sửa: `EditItem.Cone`; `MapEditor.SetCone / SetConeDirection / SetConeViewAngle` (chỉ camera), `SelectedCone`, `BeginRotate` + `RotateTo` + `EndDrag` (một bước hoàn tác,
  Esc / mất chuột ⇒ trả lại). `MapEditInput`: `Pending.Rotate`, Shift đọc lúc kéo. Khung Thuộc tính: ô "Vẽ hướng nhìn (camera)", "Hướng (°)", "Góc nhìn (°)".
- `--no-db`: camera mẫu có hướng trên "Tổng thể", "Tầng 1", "Toàn quốc".
- Chữ VI + EN: `MapIssue_CameraViewNotAllowed`, `MapIssue_CameraViewInvalid`, `Map_PropCameraView`, `Map_PropDirection`, `Map_PropViewAngle`.
- Test: Core 645 (+7), MapView 120 (+13, `CameraConeTests`), Infrastructure 312 (+8, trong đó test PostgreSQL: CHECK 7 trường hợp, Down / Up lại — **chủ dự án chạy**),
  Server.Ui 793 (+4: kéo tay cầm xoay, ô Thuộc tính, ảnh harness VI / EN), DeviceGateway 63, Desktop.Presentation 117 — đạt hết; `dotnet build` 0 cảnh báo.
- Sửa kèm test PostgreSQL có sẵn: `DatabaseTests.Migration_goes_down_and_up_again` — danh sách migration chạy lại thiếu `_GeoMaps` từ GIS-02, nay thêm `_GeoMaps,_CameraViews`;
  `CameraStoreTests.Migrations_match_the_model` đổi migration cuối thành `_CameraViews`.
- Ảnh harness (`GeoMapPageTests.Camera_views_show_…`, nền GIS giả): mặt bằng / GIS, xem và sửa (tay cầm vàng ở đầu nón).
- Chưa kiểm: F5 trên cửa sổ thật (kéo tay cầm bằng chuột thật, Shift); test PostgreSQL; 150 % DPI.

## Kiểm tra — người kiểm tra ghi
