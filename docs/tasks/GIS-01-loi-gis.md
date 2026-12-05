# GIS-01 — Lõi bản đồ GIS: loại bản đồ, khung mặc định, Web Mercator, khung nhìn GIS, gom cụm, đếm lỗi nền — 2026-12-05

Trạng thái: **Xong mã 2026-12-05, đã commit** (mã commit ghi ở tiendotrienkhai.md mục 5) — chờ Codex review (cùng nhóm Bản đồ)
Loại: Core + bộ vẽ dùng chung `MapView` (chưa có giao diện, chưa đổi CSDL)
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-ban-do-gis.md` (đã duyệt 2026-12-05) mục 4.2, 4.3, 5, 6.

## Bối cảnh
Phiếu đầu của đợt GIS (thứ tự đã duyệt: MAP-06 → **GIS-01** → GIS-02 → GIS-03 …). Chỉ phần thuần, có test; GIS-02 lưu CSDL, GIS-03 làm giao diện GMap.NET.
Chủ dự án giao "phát triển tiếp tính năng bản đồ" 2026-12-05 — làm theo kế hoạch đã duyệt.

## Yêu cầu / tiêu chí nghiệm thu
1. Core `MapKind` (`Floor` / `Geo`) và `GeoView` (tâm vĩ / kinh độ, zoom mặc định lẻ được, zoom tối đa nguyên) trên `MapDraft`, dạng thuộc tính `init`
   (mặc định `Floor`, không khung) — không đổi chữ ký record, nơi gọi cũ không phải sửa.
2. Core `WebMercator`: vĩ / kinh độ ↔ `x`, `y` chuẩn hoá 0..1 (cùng công thức `MercatorProjection` của GMap); vĩ độ kẹp ±85,0511°; khoảng cách mặt đất (m).
3. Luật: bản đồ GIS không có ảnh nền, bắt buộc có khung mặc định hợp lệ (vĩ độ ±85,05°, kinh độ ±180°, zoom tối đa 2–20, 2 ≤ zoom mặc định ≤ zoom tối đa),
   nhãn / nhãn hàng rào không có độ lệch. Mặt bằng: `Normalize` bỏ khung GIS. Không đổi loại bản đồ sau khi tạo. Danh mục từ chối ảnh nền cho bản đồ GIS.
   Mã lỗi mới có chữ VI + EN (test `Every_map_code_has_text`).
4. `MapView`: bản sao `WebMercator` (WPF không tham chiếu Core) + test đối chiếu hai bản ở `Server.Ui.Tests`.
5. `Viewport.Geo(tâm, zoom, khung)`: ảnh 256 × 256 = cả thế giới ở zoom 0, tỉ lệ 2^zoom, không tự kẹp; `Zoom`, `Center`; phóng / dời / đổi cỡ / `CenterOn`
   giữ đúng kiểu GIS. Khung mặt bằng không đổi (78 test cũ đạt).
6. Gom cụm `MapClusters`: lưới 70 px (× DPI) gắn toạ độ thế giới (dời bản đồ không đổi cụm), hàng rào không gom, cụm ≥ 2 mục, trạng thái nặng nhất
   (báo động > mất kết nối > không rõ > kích hoạt > …), số báo động; mức zoom để một mục tách khỏi cụm; mục cách nhau < 25 m hoặc vượt zoom tối đa ⇒ xoè;
   vị trí xoè quanh tâm.
7. `TileHealth`: đếm ô nền lỗi liên tiếp, ≥ 5 ⇒ lỗi, một ô tải được ⇒ bình thường; an toàn luồng (GMap gọi từ luồng nền); báo khi đổi trạng thái.

## Được sửa — CHỈ các tệp này
- `src/Server/CmsAlarmNext.Core/Maps/Model/GeoMap.cs` (mới), `MapDraft.cs`, `MapRules.cs`, `MapProblems.cs`
- `src/Server/CmsAlarmNext.Core/Maps/UseCases/MapCatalogService.cs`
- `src/Shared/CmsAlarmNext.MapView/WebMercator.cs`, `MapClusters.cs`, `TileHealth.cs` (mới), `Viewport.cs`
- `src/Server/CmsAlarmNext.Server.Ui/Resources/Strings.resx`, `Strings.en-US.resx` — chỉ thêm khoá `MapIssue_*` / `MapField_*` mới
- Test: `tests/CmsAlarmNext.Core.Tests/GeoMapTests.cs`, `tests/CmsAlarmNext.MapView.Tests/GeoViewportTests.cs`, `MapClustersTests.cs`, `TileHealthTests.cs`,
  `tests/CmsAlarmNext.Server.Ui.Tests/GeoParityTests.cs` (mới)
- `docs/tasks/GIS-01-loi-gis.md`, `tiendotrienkhai.md`

## Không được
- Đổi CSDL / EF (GIS-02), thêm gói GMap.NET (GIS-03), sửa giao diện; `MapView` không tham chiếu Core / gói ngoài; commit khi chủ dự án chưa yêu cầu; push.

## Bẫy liên quan
- CLAUDE.md Gotcha 5 (bin bị khoá ⇒ `--artifacts-path`), Gotcha 6 (CRLF).
- Nơi lưu EF chưa lưu `Kind` / `DefaultView` tới GIS-02 — chưa có giao diện tạo bản đồ GIS nên không gặp.
- Resx Server UI: HT-03 (Codex) chưa giao — không trùng.

## Tự kiểm
- `dotnet build CmsAlarmNext.sln --artifacts-path <tạm>` 0 cảnh báo; `dotnet test` các project Core, MapView, Server.Ui.

## Kết quả — người triển khai ghi

Claude, 2026-12-05, nhánh `main`, chủ dự án yêu cầu commit 2026-12-05.

- Tệp đã sửa: đúng mục "Được sửa" (Core `GeoMap.cs` mới — `MapKind`, `GeoView`, `WebMercator`; `MapDraft` thêm `Kind`, `DefaultView`, `CreateGeo`;
  `MapRules` luật GIS + `ChangedFields`; `MapProblems` thêm 4 mã + 2 trường; `MapCatalogService` chặn đổi loại, chặn ảnh nền GIS, chữ nhật ký;
  `MapView` `WebMercator`, `MapClusters`, `TileHealth` mới, `Viewport.Geo` / `IsGeo` / `Zoom` / `Center`; resx VI + EN 6 khoá).
- Quyết định nhỏ trong phạm vi: zoom mặc định kiểu `double` (lẻ được), zoom tối đa `int`; mặc định Việt Nam (16,0; 106,5) zoom 6, tối đa 18;
  trạng thái cụm: báo động > mất kết nối > không rõ > kích hoạt > bật > bỏ qua > tắt dùng > bình thường > tắt > trống; "tách khỏi cụm" dùng khoảng cách
  Chebyshev (chắc chắn khác ô lưới), phóng tới mức nguyên; `TileHealth.Changed` không mang giá trị — nơi nghe đọc lại `IsFailing` (an toàn khi nhiều luồng).
- Đã kiểm: `dotnet build CmsAlarmNext.sln --artifacts-path <tạm>` 0 cảnh báo, 0 lỗi. Test: MapView 107 (78 cũ + 29 mới), Core 623 (+24),
  Infrastructure 285, Server.Ui 743 (+2, gồm `Every_map_code_has_text`) — đạt hết.
- Chưa kiểm / lý do: đối chiếu `Viewport.Geo` với `FromLatLngToLocal` của GMap.NET (≤ 1 px) — GIS-03 mới có gói GMap; hiện test đối chiếu với công thức
  EPSG:3857 theo mét. Nơi lưu EF chưa lưu `Kind` / `DefaultView` (GIS-02) — chưa có giao diện tạo bản đồ GIS nên chưa gặp.

## Kiểm tra — người kiểm tra ghi
