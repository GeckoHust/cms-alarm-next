# GD-02 Trang Thiết bị + bản sao CSDL `cmsalarm_next` — review code

## Vòng 1

- **Mốc code:** `main` HEAD `af081b4` (chỉ tài liệu). **Toàn bộ code chưa commit** (untracked): `src/`, `tests/`, `scripts/`,
  `CmsAlarmNext.sln`, `Directory.*.props`, `global.json`. Code GD-01 (khung giao diện) cũng chưa commit nhưng **không thuộc phạm vi** vòng này,
  trừ chỗ GD-02 sửa vào (liệt kê dưới). SDK .NET 10.0.4xx (`global.json`).
- **Kế hoạch:** `docs/Ke-hoach-giao-dien-server.md` mục 5 (Trang Thiết bị), mục 9 (đợt GD-02), kết quả ở mục 15 (GD-02) và mục 16 (bản sao CSDL).
  Bản sao CSDL theo kế hoạch đã được chủ dự án duyệt trong phiên Claude (tóm tắt ở mục 16).
- **Phạm vi và tệp chính:**
  - Hợp đồng dữ liệu: `src/Server/CmsAlarmNext.Server.Ui/Data/Devices.cs` (`IDeviceCatalog`, record, `DeviceIssue`), `Data/UiServices.cs` (thêm `Devices`, `DeviceSourceName`).
  - Logic thuần: `Ui/Devices/DeviceBatchGenerator.cs` (dải IP, mẫu mã, mã / IP kế tiếp), `Ui/Devices/DeviceWorkbook.cs` (ClosedXML, đọc / ghi Excel).
  - Giao diện: `Ui/Pages/DevicesPage.cs`, `Ui/Pages/DeviceEditorPanel.cs`, `Ui/Pages/DeviceDialogs.cs`, `Ui/Controls/UiGrid.cs`,
    `Ui/Localization/DeviceFormat.cs`, `Ui/Localization/UiText.cs` (thêm `GetFor`), `Ui/Shell/PageCatalog.cs`, `Ui/Shell/MainForm.cs` (nhãn nguồn dữ liệu),
    `Ui/Resources/Strings.resx` + `Strings.en-US.resx` (~171 khoá mới, bỏ `Planned_Devices`).
  - Dữ liệu mẫu: `src/Server/CmsAlarmNext.Server/Demo/DemoDeviceCatalog.cs`, `Demo/DemoEnvironment.cs`, `Demo/DemoServerStatusSource.cs`, `Demo/README.md`, `Program.cs`
    (`--demo-devices=N`, `--legacy-db=…`).
  - Đọc CSDL CMS cũ (chỉ đọc): `src/Server/CmsAlarmNext.Server/Legacy/LegacyDeviceMapper.cs`, `Legacy/LegacyDeviceCatalog.cs` (Npgsql 10.0.3, chỉ ở exe).
  - Script: `scripts/dev/New-CmsAlarmNextDb.ps1` (pg_dump → createdb → pg_restore → so số dòng).
  - Gói: `Directory.Packages.props` (ClosedXML 0.105.1, Npgsql 10.0.3), `CmsAlarmNext.Server.Ui.csproj`, `CmsAlarmNext.Server.csproj`.
  - Test: `tests/CmsAlarmNext.Server.Ui.Tests/` — `DeviceBatchGeneratorTests.cs`, `DeviceWorkbookTests.cs`, `DemoDeviceCatalogTests.cs`,
    `DevicesPageTests.cs`, `LegacyDeviceCatalogTests.cs`, `LocalizationTests.cs` (sửa 1 dòng).
- **Tiêu chí nghiệm thu (kế hoạch mục 5, 9, 16):**
  - Danh sách phẳng, bỏ Line; tìm / lọc / sắp xếp / chọn cột; thêm, nhân bản, thêm hàng loạt có xem trước, sửa hàng loạt; xoá mềm có ảnh hưởng + "Tắt thay vì xoá", khôi phục;
    nhập Excel có xem trước, khớp theo **mã thiết bị** (Q-UI1), **áp dụng nguyên khối** (một dòng lỗi ⇒ không lưu gì), không xoá thiết bị vắng trong tệp; xuất Excel đúng mẫu nhập;
    tab Kênh + walk test; phím tắt; lưới 5 000 dòng.
  - Form không chứa luật nghiệp vụ (luật ở nơi cài `IDeviceCatalog`); mọi thao tác ghi qua đăng nhập quản trị (fail-closed).
  - Bản mẫu không mở socket tới thiết bị; VI / EN đủ khoá.
  - Bản sao: không ghi vào `monitoringdb`; `cmsalarm_next` khớp số dòng; trang chỉ đọc, từ chối trỏ vào CSDL gốc, không SELECT cột mật khẩu, không kết nối ADAM.
- **Điểm cần soi:**
  1. Ranh giới Ui ↔ nghiệp vụ: `IDeviceCatalog` có đủ để thay bằng UseCase thật (WPF / API dùng chung) không; luật nào lọt vào form.
  2. Đăng nhập: thao tác ghi có đường nào không qua `AdminGate` / phiên hết hạn khi hộp thoại đang mở (`RequireActor` gọi lại trước khi ghi).
  3. Áp dụng nhập nguyên khối và kiểm lại lúc áp dụng (`DemoDeviceCatalog.Plan`); trùng mã trong tệp, mã của thiết bị đã xoá, trùng IP + cổng + unit
     tính trên trạng thái **sau** nhập; cột vắng ⇒ giữ giá trị cũ, ô trống ⇒ xoá giá trị (`DeviceWorkbook`).
  4. Đồng thời: `Revision` khi sửa (Server + WPF cùng sửa); luồng hẹn giờ giả lập vs luồng giao diện (`DemoDeviceCatalog` khoá, snapshot).
  5. Lưới ảo: giữ chọn / cuộn khi dựng lại mỗi giây (`RestoreSelection`), chỉ số dòng lệch khi danh sách đổi giữa lúc thao tác (xoá / sửa hàng loạt lấy Id).
  6. Trạng thái "Chưa rõ" không bị coi là mất kết nối (Tổng quan, lọc, sắp xếp); "Kiểm tra kết nối" lỗi ⇒ chưa rõ, không phải thất bại.
  7. Excel: tệp đang mở trong Excel, tệp hỏng, tệp lớn (giới hạn 10 000 dòng), kiểu ô số / bool / text; đọc trên luồng nền dùng `UiText` tĩnh.
  8. Đọc CSDL cũ: chặn `monitoringdb` có lách được không (khoảng trắng, hoa thường, tham số khác như `Search Path`, `Host` khác); giao dịch READ ONLY;
     map bỏ Line (IP ở `tblline.comport`, cổng ở `baudrate`, `ioindex` từ 0, `normalstate` 1 = NC — **suy luận, chưa đối chiếu code CMS cũ**, nếu Codex đọc được
     `D:\My Projects\Github\cms_alarm_x64` thì kiểm, chỉ đọc).
  9. Script bản sao: không thể ghi vào nguồn; `-Replace` có xác nhận; lỗi giữa chừng để lại đích dở dang; so số dòng khi CMS cũ đang ghi.
  10. Tài nguyên: Dispose timer / ContextMenuStrip / hộp thoại; sự kiện tĩnh `UiText.CultureChanged`; `async void` handler có bắt lỗi.
- **Ngoài phạm vi / không báo lại:** các mục kế hoạch đã ghi ở `docs/reviews/2026-11-21-giao-dien-server/scope.md` và
  `docs/reviews/2026-11-21-ke-hoach-truoc-trien-khai/`; luật trong `Demo/` là **dữ liệu mẫu, không phải đặc tả** (kế hoạch mục 11) — chỉ báo khi làm giao diện hiện sai
  hoặc vi phạm an toàn; `UiGrid` lặp phần tạo lưới của `LogPage` (đã biết, giữ phạm vi).
- **Kiểm chứng đã có:** `dotnet build CmsAlarmNext.sln` xanh (TreatWarningsAsErrors); `dotnet test` 96/96, gồm test tích hợp đọc `cmsalarm_next`
  (chỉ chạy khi đặt `CMSNEXT_LEGACY_DB` + mật khẩu); script đã chạy: 23/23 bảng khớp, nguồn không đổi. **Chưa F5 xem giao diện**, chưa đo DPI 150 %.
- **Môi trường chạy an toàn cho Codex:** được chạy `dotnet build` / `dotnet test` (test giao diện chỉ dựng form trên STA, không hiện cửa sổ).
  **Không** chạy `New-CmsAlarmNextDb.ps1`, không kết nối PostgreSQL / SQL Server, không chạy app với `--legacy-db`, không kết nối thiết bị.
  Không sửa mã nguồn, kế hoạch; không commit.
