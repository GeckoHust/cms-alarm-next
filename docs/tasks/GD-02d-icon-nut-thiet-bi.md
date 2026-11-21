# GD-02d — Icon Font Awesome cho nút và menu trang Thiết bị, hộp thoại thiết bị / kênh — 2026-11-21

Trạng thái: Chờ kiểm tra (chủ dự án duyệt 2026-11-21 "Duyệt, gồm hộp thoại"; Claude làm xong cùng ngày, commit `fb97d12` trên `main`)
Loại: Giao diện
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, phiếu `GD-02b-hoan-thien-giao-dien-thiet-bi.md`, `GD-02c-kenh-them-xoa-loc-thiet-bi.md`.

## Bối cảnh
Chủ dự án yêu cầu 2026-11-21: "Hoàn thiện tiếp giao diện module thiết bị, các nút thêm sửa xoá… dùng icon Font Awesome".
Nút hiện chỉ có chữ, "+  " và "  ▾" ghép tay vào chữ. Gói `FontAwesome.Sharp` 6.6.0 đã có (trang Tổng quan, menu trái) — không thêm gói.

## Yêu cầu / tiêu chí nghiệm thu
1. Hàm phụ `UiIcons` (Controls/): gắn icon vào `Button` / `ToolStripMenuItem` có sẵn, không thay control.
   - Icon cùng màu chữ của nút (nút chính chữ tối, nút xoá đỏ, nút phụ sáng); đổi màu chữ / phông (DPI) ⇒ vẽ lại icon.
   - Nút / mục bị tắt: WinForms tự vẽ ảnh mờ (`DrawImageDisabled`); hộp thoại đổi nút chính bị tắt sang kiểu nút phụ ⇒ icon theo màu mới.
   - Gắn lại icon khác (nút thu / mở khung kênh) không đăng ký sự kiện lặp; ảnh cũ được giải phóng; control bị huỷ ⇒ giải phóng ảnh.
   - Icon menu vẽ theo `ImageScalingSize` của menu chứa (không phóng ảnh 16 px ở DPI cao).
2. Bảng icon:

| Nút / mục | Icon |
|---|---|
| Thêm thiết bị, Thêm kênh (thanh lệnh, khung kênh trống, menu) | `Plus` (bỏ "+  " trong chữ) |
| Sửa, Sửa kênh, Sửa hàng loạt | `PenToSquare` |
| Nhân bản | `Clone` |
| Xoá (thiết bị, kênh) | `TrashCan` |
| Khôi phục | `TrashArrowUp` |
| Khác ▾ | `EllipsisVertical` (giữ "▾") |
| Thêm hàng loạt | `LayerGroup` |
| Nhập / Xuất Excel | `FileImport` / `FileExport` |
| Cột hiển thị | `TableColumns` |
| Xem kênh / Đến thiết bị | `ListUl` / `Microchip` |
| Đặt lại (walk test) | `RotateLeft` |
| Thu / mở khung kênh | `ChevronDown` / `ChevronUp` |
| Hộp thoại: Lưu / Áp dụng / Tạo / Nhập | `FloppyDisk` / `Check` / `Plus` / `FileImport` |
| Hộp thoại: Xoá / Tắt thay vì xoá / Huỷ | `TrashCan` / `Ban` / `Xmark` |
| Hộp sửa thiết bị: Thử kết nối | `PlugCircleCheck` |

## Được sửa — CHỈ các tệp này
- `src/Server/CmsAlarmNext.Server.Ui/Controls/UiIcons.cs` (mới)
- `src/Server/CmsAlarmNext.Server.Ui/Pages/DevicesPage.cs`, `Pages/DeviceDialogs.cs`, `Pages/DeviceEditorPanel.cs`
- `tests/CmsAlarmNext.Server.Ui.Tests/UiIconsTests.cs` (mới)
- docs/tasks/GD-02d-icon-nut-thiet-bi.md — người triển khai chỉ ghi Kết quả và trạng thái.

## Không được
- Đổi chữ resx, thêm / nâng gói, đổi hành vi lệnh, commit khi chủ dự án chưa yêu cầu, push.

## Bẫy liên quan
- `Tag` của nút đã dùng chỗ khác — không lưu icon vào `Tag`.
- Nút chính bị tắt trong hộp thoại đổi `ForeColor` (ApplyOkStyle) — icon phải theo `ForeColorChanged`, không chỉ `EnabledChanged`.
- Tệp `.cs` CRLF, UTF-8 không BOM.

## Tự kiểm
- `dotnet build` 0 cảnh báo; `dotnet test tests\CmsAlarmNext.Server.Ui.Tests`; `.\build.ps1 -ChecksOnly`.
- Dựng trang / hộp thoại ẩn, vẽ ra ảnh để xem icon (VI và EN).

## Kết quả — người triển khai ghi
- Tệp đã sửa: `Controls/UiIcons.cs` (mới), `Pages/DevicesPage.cs`, `Pages/DeviceDialogs.cs`, `Pages/DeviceEditorPanel.cs`,
  `tests/CmsAlarmNext.Server.Ui.Tests/UiIconsTests.cs` (mới, 6 test).
- Đã kiểm / kết quả: `dotnet build CmsAlarmNext.sln` 0 cảnh báo, 0 lỗi; `dotnet test tests\CmsAlarmNext.Server.Ui.Tests` 139/139 đạt.
  Dựng ẩn và vẽ ảnh trang Thiết bị, tab Kênh, hộp Xoá thiết bị, Sửa hàng loạt ở VI và EN: icon đúng màu (nút chính chữ tối, Xoá đỏ,
  nút phụ sáng), không còn "+  " ghép tay.
- Lỗi gặp khi làm: nút "Ẩn kênh" (ảnh + chữ, trong ô AutoSize của TableLayoutPanel) bị cụt thành "Ẩn kên" — bảng đo nút theo độ rộng ô,
  nút ảnh + chữ trả 75 px thay vì 81 px. Bọc FlowLayoutPanel không đỡ. Xử lý: nút này tắt AutoSize, đặt `Size = GetPreferredSize(Size.Empty)`
  sau khi đổi chữ; ghi bẫy ở đầu `UiIcons`; test chặn.
- Chưa kiểm / lý do: `.\build.ps1 -ChecksOnly` — repo hiện chưa có `build.ps1` (phiếu không đổi resx). Menu thả / chuột phải chưa vẽ ra ảnh
  (chỉ test cỡ icon theo `ImageScalingSize`). Chưa xem bằng ShowDialog trên màn hình thật; chưa đo DPI 150 %.

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
