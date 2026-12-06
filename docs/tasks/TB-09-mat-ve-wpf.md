# TB-09 — Mặt vẽ WPF cho bộ vẽ bản đồ + control xem mặt bằng

Trạng thái: **đã commit** — chờ Codex review (chủ dự án giao "Làm TB-09" 2026-12-06)
Loại: Client WPF (hạ tầng vẽ)
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`; `docs/Ke-hoach-client-truc-ban.md` mục 2.2, 4 (TB-09); `docs/Ke-hoach-ban-do-gis.md` mục 5 (TB-09 / TB-10 / GIS-05);
`src/Shared/CmsAlarmNext.MapView/IMapCanvas.cs`; bản WinForms `Server.Ui/Maps/GdiMapCanvas.cs`, `MapCanvas.cs`, `MapBackground.cs`.

## Bối cảnh
Bộ vẽ bản đồ (`CmsAlarmNext.MapView`) dùng chung WinForms + WPF qua `IMapCanvas`. Server UI đã có mặt vẽ GDI+; client WPF chưa có —
tab Bản đồ của màn trực ban còn là khung chỗ (TB-02). TB-09 làm phần vẽ; TB-10 nối dữ liệu (`IMapApi`, cây, dựng cảnh, nhảy báo động);
GIS-05 dùng lại mặt vẽ này trong lớp con `GMapControl`.

## Phương án
1. **`WpfMapCanvas : IMapCanvas`** trên `DrawingContext` (toạ độ DIP; bố cục dùng `DpiScale = 1`, WPF tự phóng theo DPI màn hình):
   - bút bo tròn đầu / khớp, nét đứt cùng mẫu GDI+ (2,2 / 1,6 × độ dày); màu `System.Drawing.Color` ⇒ brush / pen đóng băng (`Freeze`), dùng lại;
   - chữ: `FormattedText` Segoe UI, cỡ pt ⇒ DIP (× 96 / 72), đo có bộ nhớ đệm;
   - `DrawCached` ⇒ `DrawingGroup` theo khoá (vẽ một lần, chèn nhiều lần bằng dời toạ độ) — tương ứng hình nhỏ bitmap của GDI+, trần 6 000 khoá;
   - icon tự thêm: `ImageSource` theo khoá, giữ tỉ lệ, giữa khung.
2. **Cung tròn theo quy ước GDI+** (`ArcGeometry`, thuần, test được): góc đo theo **điểm thật trên elip** (không phải góc tham số), 0° = phải, chiều kim
   đồng hồ, quét âm ngược chiều, |quét| ≥ 360° = cả elip; `FillPie` = tâm → cung → khép.
3. **Ảnh nền xoay theo EXIF** (`MapImageDecoder`): đọc hướng chụp (`/app1/ifd/{ushort=274}`), 8 hướng như `MapBackground` của Server UI; giới hạn
   `MaxPixels` như lõi; giải mã xong `Freeze` để dùng từ luồng nền; ảnh hỏng ⇒ `InvalidDataException`.
4. **`FloorMapView`** (control xem mặt bằng, chỉ xem — chưa sửa, chưa GIS):
   - `Open(scene, background)`, `UpdateScene(scene)` (giữ khung nhìn), `FitToView`, `ZoomIn/Out`, `CenterOn(key)`, `ShowLabels`, `SetCustomIcons`;
   - chuột: lăn = phóng tại con trỏ, kéo trái = dời, bấm / bấm đúp / chuột phải mục ⇒ sự kiện `ItemClick` / `ItemDoubleClick` / `ItemContext`,
     `HoverChanged`, `ViewportChanged`, `UserMoved`; phím mũi tên / + / − / Home (vừa khung);
   - **nhấp nháy hai lớp**: lớp nền ảnh + hai bản ghi cảnh (pha sáng, pha tối) dựng sẵn — mỗi nhịp 500 ms chỉ đổi lớp hiện, không vẽ lại; không có mục
     nháy thì chỉ một bản ghi, tắt bộ hẹn giờ; ẩn control ⇒ dừng;
   - đang kéo / lăn: biến đổi (dời / phóng) bản ghi cũ ngay, dựng lại bố cục sau 150 ms dừng tay (như "settle" của Server UI).
5. Test: project mới **`tests/CmsAlarmNext.Desktop.Tests`** (net10.0-windows, WPF, chạy STA) — toán cung; hướng EXIF (ảnh JPEG tạo trong test);
   vẽ thử `RenderTargetBitmap` (màu tại tâm từng trạng thái, nét đứt, nhãn, cache dùng lại, icon tự thêm); control (mở, phóng, dời, bấm trúng mục,
   nháy hai lớp đổi pha không dựng lại). Ảnh so với Server UI: harness `CMS_UI_PREVIEW_DIR` vẽ cùng cảnh mẫu.

## Không làm (phiếu sau)
- Nối tab Bản đồ với dữ liệu, cây bản đồ, nhảy báo động, tải ảnh qua API (TB-10). GIS, nền ô (GIS-05). Sửa bản đồ trên client (không có trong GĐ C1).

## Được sửa
- `src/Clients/CmsAlarmNext.Desktop/CmsAlarmNext.Desktop.csproj` (tham chiếu MapView), `src/Clients/CmsAlarmNext.Desktop/Maps/*` (mới)
- `tests/CmsAlarmNext.Desktop.Tests/*` (mới), `CmsAlarmNext.sln`
- `docs/tasks/TB-09-mat-ve-wpf.md`, `tiendotrienkhai.md`

## Không được
- Sửa `CmsAlarmNext.MapView` (bộ vẽ dùng chung) — cần thì báo; sửa Server UI; thêm gói NuGet; commit khi chưa được yêu cầu; push.

## Bẫy liên quan
- Gotcha 5 (`--artifacts-path`), Gotcha 6 (CRLF). Test WPF phải chạy STA; `RenderTargetBitmap` cần `Measure` / `Arrange` trước khi vẽ.
- GDI+ `DrawArc` đo góc trên elip thật — chép thẳng sang `ArcSegment` theo góc tham số sẽ lệch với elip dẹt.
- Brush / pen / `DrawingGroup` không `Freeze` ⇒ chậm và không dùng được từ luồng khác.
- Nhấp nháy: không dựng lại cả cảnh mỗi 500 ms (2 000 mục).

## Tự kiểm
- `dotnet build CmsAlarmNext.sln --artifacts-path <tạm>` 0 cảnh báo; `dotnet test` các project liên quan; ảnh harness WPF cạnh ảnh Server UI.

## Kết quả — người triển khai ghi

Claude, 2026-12-06. Commit "TB-09: …" trên `main` (hash: `git log --grep TB-09`).

- `src/Clients/CmsAlarmNext.Desktop/Maps/`: `ArcGeometry` (cung / quạt quy ước GDI+), `MapImageDecoder` (EXIF 8 hướng, trần 40 triệu điểm ảnh, `Freeze`),
  `WpfMapCanvas` + `WpfMapCache` (bút / cọ đóng băng dùng lại, đo chữ, hình nhỏ `DrawingGroup` cắt theo cỡ, icon tự thêm), `FloorMapView`
  (ba lớp `DrawingVisual`: nền ảnh, pha tối, pha sáng — nháy chỉ đổi `Opacity`; kéo / lăn biến đổi bản ghi, 150 ms sau ghi lại; bấm chọn luôn theo khung nhìn hiện tại).
  Desktop thêm tham chiếu `CmsAlarmNext.MapView`. Chưa gắn vào tab Bản đồ (TB-10).
- Project mới `tests/CmsAlarmNext.Desktop.Tests` (net10.0-windows, STA), vào sln: 28 test — góc / cung / quạt, EXIF 8 hướng + ảnh hỏng, vẽ thử hình / nét đứt / chữ /
  hình nhỏ / icon tự thêm, control (mở vừa khung, bấm trúng, nháy không ghi lại, ẩn thì dừng, phóng rồi ghi lại khi dừng tay).
- Tự kiểm: `dotnet build CmsAlarmNext.sln` 0 cảnh báo; Desktop.Tests 28, Desktop.Presentation 117, MapView 121 đạt. Ảnh harness `tb09-states-on` / `-off`
  (mọi trạng thái, nón camera, hàng rào, số liên kết) khớp cách vẽ của Server UI.
- Chưa kiểm: 150 % DPI / hai màn hình (TB-13), hiệu năng 2 000 mục trên máy thật, thao tác chuột thật (chỉ thử qua API control).

## Kiểm tra — người kiểm tra ghi
