# TB-10 — Bản đồ trực ban trên client WPF

Trạng thái: **đã commit** — chờ chủ dự án F5 + Codex review (chủ dự án giao "Commit rồi làm TB-10" 2026-12-06)
Loại: Client WPF (tính năng)
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`; `docs/Ke-hoach-ban-do-gis.md` mục 4.5, 4.6, 5; `docs/Ke-hoach-client-truc-ban.md` mục 2.3, 4 (TB-10), 6 (câu 6);
`docs/tasks/TB-09-mat-ve-wpf.md`; lõi `Core/Maps/Model/MapAlarms.cs` (`MapJump`), `MapTree.cs` (`FindDeepest`); Server UI `Maps/MapSceneBuilder.cs`,
`Pages/MapPage.cs` (`UpdateAlarms`, `GoToAlarm`).

## Bối cảnh
TB-09 đã có mặt vẽ WPF + `FloorMapView` nhưng tab Bản đồ của màn trực ban vẫn là khung chỗ; `Client.Sdk` chưa có `IMapApi`. Client không tham chiếu Core
⇒ chép quy tắc chọn bản đồ / nhảy báo động (kèm chép test). Client chưa có luồng realtime (TB-03 / TB-05).

Chủ dự án chốt 2026-12-06:
- Tự chuyển khi đang xem tab Vụ / Site: **không chiếm vùng giữa** — bản đồ trong tab Bản đồ vẫn tự chuyển, tab Bản đồ hiện dấu đỏ (câu 6 kế hoạch client).
- Cập nhật trạng thái trước khi có realtime: **hỏi lại mỗi 2 s** qua `IMapApi.GetLiveAsync` khi đang trực; dữ liệu giả có **chuột phải đầu vào → "Thử báo động"**
  (như MAP-06) để thấy Tự chuyển khi F5. TB-05 thay việc hỏi lại bằng luồng realtime.

## Phương án
1. **`Client.Sdk`**: `Contracts/MapContracts.cs` (DTO bản đồ: danh mục, mục, nhãn, hàng rào, hướng camera, trạng thái điểm, tóm tắt bản đồ con, báo động bản đồ)
   + `IMapApi` (`GetCatalogAsync`, `GetLiveAsync`, `GetImageAsync(imageId)`, `GetIconAsync(iconId)`, `CanTestAlarm` / `TestAlarmAsync`); `UnsupportedMapApi` (fail-closed).
   Tên đối tượng do Server gửi kèm mục (client không tra thiết bị). Trạng thái điểm là **kết quả** của Server (client không tính luật trạng thái); giá trị lạ ⇒ "?".
2. **`Client.Sdk.Fake`**: `SampleMaps` (3 mặt bằng: Kho Long Biên → Kho 1, Kho 2; Văn phòng Cầu Giấy; đầu vào / đầu ra / camera có nón / liên kết / hàng rào; một ảnh hỏng
   hai lần đầu để thấy "tải ảnh thử lại"), ảnh mặt bằng PNG tự vẽ (không thêm gói), `SampleMapApi` (độ trễ như mạng, báo động giữ 60 s, "Thử báo động").
3. **`Desktop.Presentation/Operator/Maps`** (thêm tham chiếu `CmsAlarmNext.MapView` — dùng chung, net10.0, không WPF):
   - `MapCatalogTree` — cây cha / con chịu dữ liệu hỏng (vòng, cha mất), đường dẫn, `FindDeepest` (chép `MapTree`);
   - `MapJumpRule` — chép `MapJump.Choose` (mới / tăng ưu tiên; không nhường cho ưu tiên thấp hơn cái đang theo);
   - `ClientSceneBuilder` — DTO + trạng thái ⇒ `MapScene` (báo động vẽ trên cùng, icon lạ ⇒ mặc định theo loại, số trên liên kết);
   - `OperatorMapViewModel` — cây, bản đồ đang mở, đường dẫn, cảnh, "Tự chuyển" (lưu tuỳ chọn máy), nhãn, hỏi lại 2 s, lần đọc đầu không nhảy,
     tải ảnh thử lại có giới hạn (3 lần, 1 / 2 / 4 s) rồi báo lỗi + nút "Thử lại", ảnh hỏng (không giải mã được) không thử lại; yêu cầu đưa mục vào giữa;
   - `OperatorViewModel`: tạo bản đồ trực ban, dấu đỏ trên tab Bản đồ khi tự chuyển lúc đang xem tab khác, xoá khi mở tab Bản đồ.
4. **`Desktop`**: `Views/Operator/OperatorMapView.xaml` — cây bản đồ (thu gọn được), thanh: đường dẫn, Tự chuyển, Nhãn, phóng / vừa khung; `FloorMapView` (TB-09);
   lớp phủ đang tải / lỗi + Thử lại / bản đồ GIS (để GIS-05) / chưa có bản đồ; chuột phải đầu vào → "Thử báo động" khi nguồn cho phép. Giải mã ảnh nền / icon tự thêm
   ở luồng nền (`MapImageDecoder`). `OperatorView.xaml` thay khung chỗ; `App.xaml.cs` đăng ký `IMapApi` (giả / chưa hỗ trợ).
5. Test: Presentation — cây (vòng, cha mất, sâu nhất), quy tắc nhảy (chép test lõi), dựng cảnh, ViewModel (mở, đổi bản đồ, tự chuyển / tắt / lần đầu, dấu đỏ,
   thử lại ảnh, hỏi lại dừng khi đóng), dữ liệu giả; Desktop — control gắn ViewModel, ảnh harness `CMS_UI_PREVIEW_DIR`.

## Không làm (phiếu sau)
- GIS trong client, nút vị trí, tìm cục bộ, Cài đặt nền (GIS-05). Luồng realtime / `MonitorStore` (TB-03 / TB-05). Dải báo động bản đồ kiểu Server UI.
- Lọc cây theo site đang chọn bên trái (mọi bản đồ đều xét khi nhảy). Sửa bản đồ trên client.

## Được sửa
- `src/Clients/CmsAlarmNext.Client.Sdk/IMapApi.cs`, `Contracts/MapContracts.cs` (mới)
- `src/Clients/CmsAlarmNext.Client.Sdk.Fake/SampleMaps.cs`, `SampleMapApi.cs`, `FloorPlanImage.cs` (mới), `SampleWorld.cs` (lộ `DeviceId(n)` cho bản đồ mẫu)
- `src/Clients/CmsAlarmNext.Desktop.Presentation/CmsAlarmNext.Desktop.Presentation.csproj`, `Preferences.cs`, `Operator/OperatorViewModel.cs`, `Operator/Maps/*` (mới)
- `src/Clients/CmsAlarmNext.Desktop/App.xaml.cs`, `Views/Operator/OperatorView.xaml`, `Views/Operator/OperatorMapView.xaml(.cs)` (mới), `Resources/Strings*.resx` (thêm khoá)
- `tests/CmsAlarmNext.Desktop.Presentation.Tests/*`, `tests/CmsAlarmNext.Desktop.Tests/*`
- `docs/tasks/TB-10-ban-do-truc-ban.md`, `tiendotrienkhai.md`

## Không được
- Sửa `CmsAlarmNext.MapView`, Core, Server UI; thêm gói NuGet; Presentation / Sdk tham chiếu WPF, Core, `Client.Sdk.Fake`; commit khi chưa được yêu cầu; push.

## Bẫy liên quan
- Gotcha 5 (`--artifacts-path`), Gotcha 6 (CRLF). Trạng thái lạ / thiếu ⇒ "?" (không bao giờ "bình thường"). Lỗi tải danh mục / trạng thái ⇒ báo, giữ dữ liệu cũ, không giả vờ sống.
- Lần đọc đầu không tự chuyển (báo động có sẵn chỉ hiện); tự chuyển không ghi "bản đồ mở gần nhất".
- Hỏi lại 2 s: không chồng lệnh (lần trước chưa xong thì bỏ lượt); dừng khi đóng màn / đăng xuất; ảnh đến muộn của bản đồ cũ không được hiện trên bản đồ mới.
- Ảnh decode trên luồng nền phải `Freeze`; `ReadOnlyMemory<byte>` không giữ tham chiếu mảng của nguồn giả bị sửa.

## Tự kiểm
- `dotnet build CmsAlarmNext.sln --artifacts-path <tạm>` 0 cảnh báo; test Presentation, Desktop, MapView; `ShellInfrastructureTests` (luật phụ thuộc);
  khoá resx VI / EN đủ; ảnh harness tab Bản đồ.

## Kết quả — người triển khai ghi

Claude, 2026-12-06. Commit "TB-10: …" trên `main` (hash: `git log --grep TB-10`).

- `Client.Sdk`: `IMapApi` + `UnsupportedMapApi`, `Contracts/MapContracts.cs` (danh mục, mục, trạng thái điểm, tóm tắt, báo động bản đồ, `CatalogVersion`).
- `Client.Sdk.Fake`: `SampleMaps` (Kho Long Biên — Tổng thể → Kho 1, Kho 2; Văn phòng Cầu Giấy — Tầng 1; đủ trạng thái, hàng rào, nón camera, icon tự thêm,
  camera kho 2 cố ý thiếu trạng thái ⇒ "?"), `SampleMapApi` (trễ 150 ms, giữ báo động 60 s, "Thử báo động", ảnh "Kho 2" lỗi mạng 2 lần đầu), `FloorPlanImage` (PNG tự vẽ).
- `Desktop.Presentation/Operator/Maps`: `MapCatalogTree`, `MapJumpRule` (chép lõi + chép test), `ClientSceneBuilder`, `MapNodeViewModel`, `OperatorMapViewModel`
  (hỏi lại 2 s không chồng lượt, lần đầu không nhảy, tự chuyển tới bản đồ sâu nhất — chỉ mặt bằng, ảnh nền thử lại 1 / 2 / 4 s rồi "Thử lại", ảnh đến muộn bị bỏ,
  bộ đệm 8 ảnh, lỗi tải ⇒ phủ tab, lỗi cập nhật ⇒ dải "đang hiện trạng thái lúc …"). `OperatorViewModel.MapAttention` (dấu đỏ tab Bản đồ). Tuỳ chọn máy:
  `MapAutoJump`, `MapShowLabels`, `LastMapId`. Presentation thêm tham chiếu `CmsAlarmNext.MapView`.
- `Desktop`: `OperatorMapView` (cây, thanh đường dẫn / số báo động / Tự chuyển / Nhãn / phóng, dải cảnh báo, lớp phủ, menu "Thử báo động"); khung chỗ tab Bản đồ
  thay bằng view này (bỏ khoá resx `Map_Placeholder_*`, `Map_ActivePoints`); 24 khoá resx VI / EN mới.
- Test: Presentation 150 (33 mới: cây, quy tắc nhảy, dựng cảnh, ViewModel 17, dữ liệu mẫu 3); Desktop 29 (1 mới: view + ảnh nền + nhảy, luồng giao diện có
  `Application` + theme thật). Ảnh harness `tb10-overview`, `tb10-jump-store1`.
- Chưa kiểm: chạy F5 thật (chuột / bàn phím, cây chọn, menu chuột phải), 150 % DPI, nhiều bản đồ / 2 000 mục; GIS (GIS-05).

## Kiểm tra — người kiểm tra ghi
