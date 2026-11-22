# GD-02e Bỏ Mã thiết bị; Chủng loại; "Loại" thành "Mã hiệu" — review code

## Vòng 1

- **Mốc code:** `main`, HEAD `8512a95` + thay đổi **chưa commit**. Cây làm việc còn có GD-01b (thanh tiêu đề — review riêng
  `docs/reviews/2026-11-22-thanh-tieu-de/`); tệp chung hai phiếu: `Resources/Strings*.resx` (GD-01b chỉ 3 khoá `App_TitleWithVersion`,
  `Header_NotLoggedIn`, `Header_LoggedIn`), `tests/.../LoginModuleTests.cs` thuộc GD-01b.
- **Phiếu:** `docs/tasks/GD-02e-bo-ma-chung-loai-ma-hieu.md` (chủ dự án chọn "Bỏ hẳn Mã" 2026-11-22). Kế hoạch: `docs/Ke-hoach-giao-dien-server.md`
  mục 5.1 (ghi chú GD-02e), Q-UI1 (thay bằng khớp theo địa chỉ). Tham chiếu CMS cũ: `cms_alarm_x64/CMS/Enums.cs` (`DeviceType`),
  `CMS/Device Properties/LineProperty.resx` (chữ loại thiết bị), `schema/postgres/001_schema.sql` (`tblline.devicetype`).
- **Phạm vi và tệp chính:**
  - Model: `src/Server/CmsAlarmNext.Server.Ui/Data/Devices.cs` (`DeviceAddress`, `DeviceProfile.Category`, `ChannelImportRow` theo địa chỉ).
  - Luật mẫu: `src/Server/CmsAlarmNext.Server/Demo/DemoDeviceCatalog.cs` — `Plan` (nhập Excel), `ResolveAddress`, `Validate`, `SameAddress`.
  - Bản sao CSDL cũ: `Legacy/LegacyDeviceMapper.cs`, `Legacy/LegacyDeviceCatalog.cs` (SELECT thêm `devicetype`, mã hiệu chưa hỗ trợ).
  - Excel: `Devices/DeviceWorkbook.cs`; thêm hàng loạt: `Devices/DeviceBatchGenerator.cs`.
  - Giao diện: `Pages/ProfilePicker.cs` (mới), `Pages/DeviceEditorPanel.cs`, `Pages/DeviceDialogs.cs` (BulkCreate, ChannelAdd / Edit),
    `Pages/DevicesPage.cs` (cột, tìm, nhân bản, tab Kênh), `Pages/DeviceEditorDialog.cs`, `Localization/DeviceFormat.cs`, resx.
  - Test: `tests/CmsAlarmNext.Server.Ui.Tests/` — `DemoDeviceCatalogTests`, `DeviceWorkbookTests`, `DeviceBatchGeneratorTests`,
    `LegacyDeviceCatalogTests`, `ProfilePickerTests` (mới), `DevicesPage*Tests`, `ChannelManagementTests`.
- **Tiêu chí nghiệm thu:** mục "Yêu cầu" của phiếu.
- **Điểm cần soi:**
  1. `DemoDeviceCatalog.Plan` khớp theo địa chỉ: dòng không ghi cổng / unit (`ResolveAddress` — đúng một thiết bị cùng IP thì lấy thiết bị đó),
     trùng trong tệp, cập nhật không được đổi địa chỉ, kênh tìm thiết bị trên trạng thái sau nhập (gồm thiết bị mới trong cùng tệp), áp dụng nguyên khối.
     Có kịch bản nào cập nhật nhầm thiết bị hoặc tạo hai thiết bị cùng địa chỉ không.
  2. Bỏ luật "mã của thiết bị đã xoá": nay thêm thiết bị mới trùng địa chỉ thiết bị đã xoá được phép (khôi phục sẽ báo trùng địa chỉ — như trước).
  3. `ProfilePicker`: đồng bộ chủng loại / mã hiệu, sự kiện đổi mã hiệu (cổng mặc định đổi theo), `IsDirty` của khung sửa sau `Select`.
  4. Bản sao CSDL cũ: `LegacyLine.DeviceType` mặc định 0, mã hiệu rỗng không khai báo, chỉ số lạ hiện nguyên số; vẫn chỉ đọc.
  5. Chỗ còn sót phụ thuộc mã: tìm kiếm, nhãn tên trùng, nhật ký thao tác, mẫu tên kênh (`{device}` đã bỏ), sắp xếp ổn định.
- **Kiểm chứng đã có / môi trường chạy an toàn:** build 0 cảnh báo; test Core 59, Infrastructure 68 (không CSDL thật), Server.Ui 198 đạt;
  ảnh harness trang Thiết bị / khung Thêm / Thêm hàng loạt VI + EN. Chạy bản mẫu `--no-db` an toàn (không mở kết nối ra ngoài).
  Chưa kiểm: `--legacy-db` thật (cột `devicetype`), thao tác chuột thật, DPI 150 %.
