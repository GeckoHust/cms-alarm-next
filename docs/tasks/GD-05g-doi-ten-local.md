# GD-05g — Đổi tên site Local; chặn đặt tên site trùng Local — 2026-11-27

Trạng thái: Chờ kiểm tra — duyệt "Duyệt, làm luôn" 2026-11-27, Claude làm xong; commit `922636d` (2026-12-04). Trước đó: chờ duyệt phương án (chủ dự án yêu cầu 2026-11-27: "cho phép sửa tên local, chặn ko đặt tên local")
Loại: Luật danh mục + lưu trữ + giao diện
Người triển khai: Claude
Người kiểm tra: Codex

## Bối cảnh
GD-05f: Local = thiết bị / camera `SiteId null`, tên cố định "Local ★" trong resx. Nay chủ dự án muốn **đổi được tên (và mô tả) của Local**, và **không cho site khác đặt
tên "Local"**.

## Phương án đề xuất
1. **Lưu tên / mô tả Local trong bảng `system_info` có sẵn** (khoá / giá trị): khoá `local_site` = JSON `{ name, description, revision }`. Không thêm bảng, **không migration**.
   Chưa có dòng ⇒ tên mặc định "Local", mô tả "". `--no-db`: giữ trong bộ nhớ. Bản sao CMS cũ (chỉ đọc): "Local", không cho sửa.
2. `IDeviceCatalog`: thêm `LocalSite` (`DeviceSite` với `Id = Guid.Empty`, tên, mô tả, revision) và `UpdateLocalSiteAsync(expectedRevision, name, description, actor)`;
   luật như site thường (bắt buộc, ≤ 100 ký tự, mô tả ≤ giới hạn, revision cũ ⇒ `ModifiedElsewhere`), không trùng tên site nào; ghi nhật ký thao tác;
   đổi xong tăng `ConfigurationVersion` để mọi trang hiện tên mới.
3. **Chặn tên**: site thường (thêm / sửa / tạo khi nhập Excel) không được trùng **tên hiện tại của Local** (lỗi "trùng tên") và không được là **"Local"**
   (lỗi mới `SiteNameReserved` — vì ô Excel "Local" luôn hiểu là site Local). So tên không phân biệt hoa / thường như luật hiện có.
4. Giao diện: mọi chỗ đang ghi "Local ★" lấy **tên hiện tại + " ★"**. Hộp **Quản lý site** có dòng Local đứng đầu: **Sửa** được (tên, mô tả), **không Xoá** được.
   Thẻ Local ở Tổng quan hiện mô tả đã lưu (trống ⇒ "Máy chủ này").
5. Excel: ô Site ghi **tên hiện tại của Local** hoặc "Local" ⇒ Local (không tạo site mới).

## Giới hạn (đề xuất "Không sửa — hiếm")
- Tên Local không nằm trong chỉ mục duy nhất của bảng `sites` ⇒ hai người cùng lúc, một người đổi tên Local thành "X", người kia tạo site "X", có thể lọt.
  Kịch bản rất hiếm; muốn chặn tuyệt đối phải đưa Local thành dòng thật của bảng `sites` (phương án đã loại ở GD-05f).

## Được sửa (khi duyệt)
- `Server.Ui/Data/Devices.cs` (`LocalSite`, `UpdateLocalSiteAsync`, `SiteNameReserved`), `Server/Demo/DemoDeviceCatalog.cs`, `Server/Devices/{DeviceStore,EfDeviceStore}.cs`,
  `Server/Legacy/LegacyDeviceCatalog.cs`, `Server.Ui/Pages/{SitePicker,SiteManagerDialog,DevicesPage,CamerasPage,RulesPanel,RuleControls,RuleInputsPanel,
  MapEditPanel,MapPage,OverviewPage}.cs`, `Server.Ui/Shell/MainForm.cs`, `Server.Ui/Devices/DeviceWorkbook.cs`, `Server.Ui/Cameras/CameraWorkbook.cs`,
  `Server.Ui/Resources/Strings*.resx`; test liên quan; phiếu này.

## Không được
- Migration / bảng mới; ghi CSDL thật ngoài CSDL thử của test; sửa nhánh GD-05b; commit khi chưa yêu cầu; push.

## Kết quả — người triển khai ghi
- Tệp đã sửa: theo mục "Được sửa"; thêm `Pages/SiteManagerDialog.cs` (dòng Local, không xoá), `tests/CmsAlarmNext.Server.Ui.Tests/LocalSiteTests.cs` (10 test).
- Đã kiểm / kết quả: build 0 cảnh báo; dotnet test CmsAlarmNext.sln đạt hết (--artifacts-path riêng).
- Chưa kiểm / lý do: test PostgreSQL thật không chạy (máy không đặt CMSNEXT_TEST_DEVICES_DB) — phần lưu system_info chỉ kiểm bằng test thuần; chưa xem trên cửa sổ thật.

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
