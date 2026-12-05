# MAP-06 — Báo động trên trang Bản đồ (dải, tự chuyển, nhấp nháy, lệnh thử), số mục bản đồ ở hộp xoá

Người triển khai: **Claude** (2026-12-05). Người review: **Codex**.

## Vòng 1
- Mốc code/kế hoạch: `main` tại `fd45af9` + thay đổi **chưa commit** của MAP-06 (ghi mốc commit vào đây khi chủ dự án cho commit).
  Ngoài phạm vi, không xét: `docs/tasks/TB-17-giao-dien-dang-nhap.md` (phiếu chờ chủ dự án), `docs/Ke-hoach-ban-do-gis.md` (kế hoạch đã duyệt).
- Phạm vi và tệp chính: `docs/tasks/MAP-06-bao-dong-ban-do.md` mục "Được sửa" và "Kết quả"; kế hoạch `docs/Ke-hoach-ban-do.md` 3.5, 3.6, mục 6 B2 / B3;
  `docs/Ke-hoach-ban-do-gis.md` mục 5.
  - Core `Maps/UseCases/MapStateView.cs` (`Alarms`), `Maps/Model/MapTree.cs` (`FindDeepest` có lọc).
  - Server `Maps/MapCatalogs.cs` (`RaiseTest`, `IDeviceMapUsage`), `Maps/MemoryMapStore.cs` (`RemoveObjects`), `Maps/MapCatalog.cs`, `Devices/IDeviceMapUsage.cs` (mới),
    `Demo/DemoDeviceCatalog.cs`, `Demo/DemoEnvironment.cs`, `EventAlarm/ArmControl.cs`, `Legacy/LegacyDeviceCatalog.cs`.
  - Server.Ui `Pages/MapAlarmBar.cs` (mới), `Pages/MapPage.cs`, `Data/Maps.cs`, `Data/Devices.cs`, `Pages/DeviceDialogs.cs`, `Pages/CameraDialogs.cs`, `Pages/CamerasPage.cs`, hai resx.
  - Test `MapAlarmPageTests.cs` (mới), `MapStatesTests`, `MapRulesTests`, các test đổi theo chữ ký mới (`AlarmCatalogsTests`, `CamerasPageTests`, `ChannelManagementTests`,
    `DemoDeviceCatalogTests`, `DevicesPageTests`, `MapPageTests`).
  - Tài liệu mục 7 kế hoạch bản đồ: `Ke-hoach-giao-dien-server.md`, `Cau-truc-du-an-cms-alarm-next.md`, `Lo-trinh-trien-khai.md`, `Kich-ban-nghiep-vu-ban-cu.md`, `README.md`.
- Tiêu chí nghiệm thu: phiếu MAP-06 "Yêu cầu" 1–10.
- Điểm cần soi:
  - Tự chuyển: không kéo màn hình ở lần đọc đầu, khi đang sửa, khi tắt tuỳ chọn, ra bản đồ ngoài site đang làm việc; không nhường cho ưu tiên thấp hơn; không ghi "bản đồ mở gần nhất".
  - Thời gian giữ: `Prune` là phá huỷ — chỉ áp khi rời ô / Enter; kẹp 5–3600; giá trị sở thích hỏng.
  - DISARM: chỉ lệnh thành công mới bỏ giữ; chỉ luật Khi ARM của đúng site; Luôn báo giữ tới hết giờ; site null.
  - `IDeviceMapUsage` gọi **trong khoá** danh mục thiết bị: không lấy khoá khác, không gọi ngược; null = chưa biết (không coi là 0), hộp xoá hiện "?".
  - Xoá kênh: bộ nhớ gỡ mục như CASCADE (không tăng `revision`) rồi đọc lại; đọc lại lỗi ⇒ báo + nạp lại nền; thứ tự với `rules.OnChannelsDeletedAsync`.
    Phiên sửa bản đồ đang mở khi kênh bị xoá ở trang Thiết bị (bản nháp còn mục của kênh đã xoá ⇒ lưu ra sao).
  - Lệnh thử chỉ ở dữ liệu mẫu; ưu tiên / Luôn báo / site lấy từ luật và kênh; kênh không còn ⇒ không phát.
  - Dải: control dùng lại, không rò `ToolTip` / menu "+N khác"; đặt `Visible` chỉ khi đổi; VI / EN đủ khoá.
- Kiểm chứng đã có / môi trường chạy an toàn: Claude build 0 cảnh báo; toàn bộ test solution đạt (số ở phiếu); phá thử 8 điều kiện đều đỏ; ảnh harness VI / EN
  (`CMS_UI_PREVIEW_DIR`, cửa sổ ngoài màn hình). Không chạy app thật, không chạy test PostgreSQL, không thiết bị. Build / test dùng `--artifacts-path` thư mục tạm
  (bin bị Server của chủ dự án khoá — CLAUDE.md Gotcha 5).
