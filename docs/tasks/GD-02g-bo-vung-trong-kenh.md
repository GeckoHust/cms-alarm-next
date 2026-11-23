# GD-02g — Bỏ Vùng khỏi kênh — 2026-11-23

Trạng thái: Chờ kiểm tra (chủ dự án yêu cầu 2026-11-23, chọn "Bỏ hẳn khỏi kênh"; Claude làm xong cùng ngày, commit `6cb85c0` trên `main`)
Loại: Giao diện + luật danh mục mẫu
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-giao-dien-server.md` mục 5, 6 và 17, phiếu `GD-02c`, `GD-02f`, `DB-02`.

## Bối cảnh
Chủ dự án yêu cầu 2026-11-23: "bỏ vùng trong kênh đi". Hỏi lại phạm vi, chủ dự án chọn **bỏ hẳn khỏi kênh** (model, giao diện, Excel, CSDL DB-02).
Gắn vùng ↔ kênh sẽ làm ở tab Vùng của trang Hệ thống (GD-03, kế hoạch mục 6.1) — không làm trong phiếu này.

## Yêu cầu / tiêu chí nghiệm thu
1. Model: bỏ `Zone` khỏi `ChannelRecord`, `ChannelDraft`, `ChannelUpdate`, `ChannelImportRow`; bỏ `DeviceField.Zone`; `DeleteImpact` bỏ `ChannelsWithZone`
   (còn `Devices`, `Rules`, `MapItems`), `ChannelDeleteImpact` bỏ `ChannelsWithZone` (còn `Channels`, `Rules`).
2. Tab Kênh: bỏ cột Vùng (cột Tên kênh rộng ra); ô tìm không còn tìm theo vùng.
3. Hộp Thêm kênh, Sửa kênh: bỏ ô Vùng.
4. Hộp xoá thiết bị / xoá kênh: bỏ dòng "n kênh đang gắn vùng". Danh mục mẫu chưa có luật (GD-04) ⇒ số luật 0.
5. Excel sheet Kênh: không còn cột Vùng khi xuất; tệp cũ có cột Vùng vẫn nhập được (cột bị bỏ qua).
6. resx VI / EN: bỏ `ChanCol_zone`, `Field_Zone`, `Xlsx_Zone`, `Delete_ImpactZones`; chữ gợi ý ô tìm kênh bỏ "vùng".

## Được sửa — CHỈ các tệp này
- `src/Server/CmsAlarmNext.Server.Ui/Data/Devices.cs`, `Devices/DeviceWorkbook.cs`, `Pages/DevicesPage.cs`, `Pages/DeviceDialogs.cs`,
  `Resources/Strings.resx`, `Strings.en-US.resx`
- `src/Server/CmsAlarmNext.Server/Demo/DemoDeviceCatalog.cs`, `Legacy/LegacyDeviceMapper.cs`, `Legacy/LegacyDeviceCatalog.cs`
- `tests/CmsAlarmNext.Server.Ui.Tests/*` — test kênh / Excel / hộp xoá
- `docs/Ke-hoach-giao-dien-server.md` (mục 17), `docs/tasks/DB-02-thiet-bi-luu-csdl.md` (bỏ cột zone)
- docs/tasks/GD-02g-bo-vung-trong-kenh.md — người triển khai chỉ ghi Kết quả và trạng thái.

## Không được
- Làm tab Vùng / gắn vùng ↔ kênh (GD-03); đụng thẻ "Vùng đang bỏ qua" ở Tổng quan (khái niệm vùng của khu vực, không phải trường của kênh);
  commit khi chủ dự án chưa yêu cầu; push.

## Bẫy liên quan
- Tệp `.cs` / `.md` CRLF, `.resx` CRLF + BOM; không dùng `sed -i` trên tệp CRLF.
- Kiểm VI / EN đủ cặp khoá (`LocalizationTests`).

## Tự kiểm
- `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test CmsAlarmNext.sln`.
- Ảnh harness tab Kênh, hộp Thêm / Sửa kênh, hộp xoá — VI và EN.

## Kết quả — người triển khai ghi
- Tệp đã sửa: đúng danh sách trên. Test sửa: `ChannelManagementTests`, `DemoDeviceCatalogTests` (đổi test ảnh hưởng xoá thành
  `Delete_impact_counts_devices_and_map_items_without_zones`), `DeviceWorkbookTests` (+1 test tệp cũ có cột Vùng / tệp xuất không có cột Vùng),
  `DevicesPageCompletionTests`, `DevicesPageTests`, `UiIconsTests`. resx: 438 khoá mỗi bộ (bỏ 4).
- Đã kiểm / kết quả: build 0 cảnh báo, 0 lỗi; `dotnet test` 341/341 đạt (Core 59, Infrastructure 68, Server.Ui 214). Ảnh harness (cửa sổ ẩn,
  `DrawToBitmap`, tệp sở thích riêng) VI và EN: tab Kênh không còn cột Vùng; hộp Thêm kênh, Sửa kênh không còn ô Vùng; hộp xoá thiết bị chỉ còn
  "0 luật báo động" và "1 biểu tượng bản đồ".
- Chưa kiểm / lý do: chưa F5 xem trên cửa sổ thật (chủ dự án xem).

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
