# GD-02f — Danh mục Site một cấp thay Địa điểm / Khu vực — 2026-11-22

Trạng thái: Chờ kiểm tra (chủ dự án duyệt kế hoạch 2026-11-22; Claude làm xong cùng ngày, commit `6cb85c0` trên `main`)
Loại: Giao diện + luật danh mục mẫu
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-giao-dien-server.md` mục 5 và mục 17, phiếu `GD-02e`, `DB-02`.

## Bối cảnh
Chủ dự án muốn lưu thiết bị vào CSDL theo đúng giao diện (DB-02) và tổ chức thiết bị theo nhóm như VMS. Chốt 2026-11-22: **bỏ hai ô chữ
Địa điểm và Khu vực**, thay bằng **một danh mục Site một cấp** (sau sẽ mở rộng thành cây nhiều cấp kiểu VMS — bảng CSDL ở DB-02 để sẵn `parent_id`).
Khảo sát VMS (`tbl_groups`) và bài học: kế hoạch giao diện mục 17.

## Yêu cầu / tiêu chí nghiệm thu
1. Model: `DeviceSite(Id, Name, Description, Revision)`; `DeviceDraft.SiteId` (Guid?, null = chưa có site) thay `Site` + `Area`;
   `DevicePatch.Site` (`SiteChange`: đặt site / bỏ site; null = giữ); `DeviceImportRow.SiteName` thay `Site` + `Area`; `DeviceField.Area` bỏ.
2. `IDeviceCatalog`: `GetSites()` trả `DeviceSite`; bỏ `GetAreas()`; thêm `CreateSiteAsync`, `UpdateSiteAsync` (kèm revision), `DeleteSiteAsync`.
3. Luật site (danh mục mẫu): tên bắt buộc, ≤ 100 ký tự; tên duy nhất **không phân biệt hoa / thường** (`SiteNameDuplicate`); sửa với revision cũ ⇒
   `ModifiedElsewhere`; **xoá site còn thiết bị (kể cả thiết bị đã xoá mềm) bị chặn** (`SiteNotEmpty`); thiết bị gắn site không tồn tại ⇒ `SiteNotFound`.
   Mọi thao tác ghi site ghi nhật ký thao tác.
4. Trang Thiết bị: bộ lọc Site (Tất cả / Chưa có site / từng site, theo tên) ở tab Thiết bị và tab Kênh; cột "Site" hiện tên, sắp xếp theo tên;
   bỏ cột / lọc Khu vực. Nút **Quản lý site** mở hộp danh sách site (Tên, Mô tả, Số thiết bị) với Thêm / Sửa / Xoá; xoá site còn thiết bị báo lỗi.
5. Hộp Thêm / Sửa thiết bị, Thêm hàng loạt: ô chọn Site (danh sách cố định, có "(Chưa có site)"); thêm mới mặc định site đang lọc. Sửa hàng loạt:
   ô Site (tick để đổi; chọn "(Chưa có site)" = bỏ site).
6. Excel: sheet Thiết bị có cột "Site" (tên); bỏ cột Khu vực (tệp cũ còn cột Khu vực / Địa điểm: Địa điểm đọc như Site, Khu vực bỏ qua).
   Nhập: site chưa có (so tên không phân biệt hoa / thường) ⇒ **tự tạo** khi áp dụng; xem trước ghi số site sẽ tạo; áp dụng nguyên khối.
7. Bản sao CSDL cũ (`--legacy-db`): trạm (`station`) ⇒ site cùng tên (chỉ đọc).
8. Chữ VI + EN đủ (resx), không còn khoá Khu vực thừa.

## Được sửa — CHỈ các tệp này
- `src/Server/CmsAlarmNext.Server.Ui/Data/Devices.cs`
- `src/Server/CmsAlarmNext.Server.Ui/Devices/DeviceWorkbook.cs`, `Localization/DeviceFormat.cs`
- `src/Server/CmsAlarmNext.Server.Ui/Pages/DevicesPage.cs`, `Pages/DeviceDialogs.cs`, `Pages/DeviceEditorPanel.cs`, `Pages/DeviceEditorDialog.cs`,
  `Pages/SiteManagerDialog.cs` (mới), `Pages/SitePicker.cs` (mới — bổ sung khi làm), `Security/UiOperation.cs` (bổ sung khi làm)
- `src/Server/CmsAlarmNext.Server.Ui/Resources/Strings.resx`, `Strings.en-US.resx`
- `src/Server/CmsAlarmNext.Server/Demo/DemoDeviceCatalog.cs`, `Legacy/LegacyDeviceMapper.cs`, `Legacy/LegacyDeviceCatalog.cs`
- `tests/CmsAlarmNext.Server.Ui.Tests/*` — test thiết bị / Excel / bản sao CSDL cũ / site
- `docs/Ke-hoach-giao-dien-server.md` (mục 17), `docs/README.md`
- docs/tasks/GD-02f-danh-muc-site.md — người triển khai chỉ ghi Kết quả và trạng thái.

## Không được
- Ghi CSDL (việc DB-02); mở cây nhiều cấp; đổi luật địa chỉ / kênh / walk test; thêm gói; commit khi chủ dự án chưa yêu cầu; push.

## Bẫy liên quan
- Luật trong `DemoDeviceCatalog` chỉ để xem giao diện — không phải đặc tả; DB-02 dùng lại đúng luật này (chủ dự án chốt).
- So tên site: `StringComparison.OrdinalIgnoreCase` sau `Trim()` — cùng quy tắc với `name_normalized` (chữ thường) ở DB-02.
- `MaterialSkinManager` / nút ảnh + chữ AutoSize (`UiIcons`) — kiểm bằng ảnh.
- Tệp `.cs` / `.md` CRLF (Write tạo LF ⇒ đổi), `.resx` CRLF + BOM; không dùng `sed -i` thay chữ trên tệp CRLF.
- Chạy thử: `--no-db` (bản mẫu); không bấm đổi ngôn ngữ trên máy chủ dự án (tệp sở thích dùng chung).

## Tự kiểm
- `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test CmsAlarmNext.sln`.
- Test mới / sửa: luật site (thêm, trùng tên khác hoa / thường, sửa revision cũ, xoá site còn thiết bị / thiết bị đã xoá), thiết bị gắn site không tồn tại,
  sửa hàng loạt đặt / bỏ site, Excel cột Site + tự tạo site + tệp cũ có Địa điểm / Khu vực, bản sao CSDL cũ có site theo trạm, lọc theo site.
- Ảnh harness: trang Thiết bị (lọc / cột Site), hộp Quản lý site, khung sửa — VI và EN.

## Kết quả — người triển khai ghi
- Tệp đã sửa:
  - Ui: `Data/Devices.cs` (`DeviceSite`, `SiteChange`, `DeviceDraft.SiteId`, `DeviceImportRow.SiteName`, `ImportPreview.SitesToCreate`, 3 hàm site
    trong `IDeviceCatalog`, 5 lỗi site; bỏ `DeviceField.Area`), `Devices/DeviceWorkbook.cs` (cột Site = tên; đọc tiêu đề cũ "Địa điểm"; bỏ cột
    Khu vực), `Pages/DevicesPage.cs` (lọc Site ở hai tab, cột Site, menu Quản lý site…, mặc định site đang lọc), `Pages/DeviceEditorPanel.cs`,
    `Pages/DeviceEditorDialog.cs`, `Pages/DeviceDialogs.cs` (Thêm / Sửa hàng loạt, xem trước nhập ghi site sẽ tạo), `Pages/SitePicker.cs` (mới),
    `Pages/SiteManagerDialog.cs` (mới: `SiteManagerDialog`, `SiteEditDialog`), resx VI / EN (đổi chữ 3 khoá, bỏ 3 khoá Khu vực, thêm 22 khoá; 442 khoá mỗi bộ).
  - **Ngoài danh sách (bổ sung, cần cho hộp Quản lý site):** `Security/UiOperation.cs` — thao tác `SiteManage` (quyền `devices.manage`);
    `Pages/SitePicker.cs` (mới — ô chọn Site dùng chung ba hộp). `docs/README.md` không cần sửa (chỉ mục trỏ cả thư mục `tasks/`).
  - Server: `Demo/DemoDeviceCatalog.cs` (danh mục site mẫu + luật site; nhập Excel khớp tên site không phân biệt hoa / thường, tạo site mới nguyên khối),
    `Legacy/LegacyDeviceMapper.cs` (trạm ⇒ site, id ổn định theo tên), `Legacy/LegacyDeviceCatalog.cs` (ghi site ⇒ `ReadOnlySource`).
  - Test: `SiteCatalogTests.cs` (mới, 13 test); sửa `ChannelManagementTests`, `DemoDeviceCatalogTests`, `DeviceWorkbookTests`,
    `DevicesPageCompletionTests`, `DevicesPageTests`, `LegacyDeviceCatalogTests` (+1 test trạm trùng tên / tên trống).
  - Tài liệu: `docs/Ke-hoach-giao-dien-server.md` mục 17 (bài học nhóm của VMS cho lúc mở cây).
- Đã kiểm / kết quả:
  - `dotnet build CmsAlarmNext.sln`: 0 cảnh báo, 0 lỗi. `dotnet test CmsAlarmNext.sln`: 339/339 đạt (Core 59, Infrastructure 68, Server.Ui 212).
  - Ảnh harness (cửa sổ ẩn, `DrawToBitmap`, tệp sở thích riêng — không đụng sở thích / tiến trình của chủ dự án), VI và EN: trang Thiết bị
    (cột Site; lọc một site ⇒ 14 / 59; lọc "Chưa có site" ⇒ 2 / 59), hộp Thêm thiết bị (ô Site mặc định site đang lọc), Thêm hàng loạt, Sửa hàng loạt,
    Quản lý site (xoá site còn thiết bị ⇒ báo lỗi, site giữ nguyên), Sửa site, xem trước nhập ("Sẽ tạo 2 site mới: …").
- Chưa kiểm / lý do:
  - Chưa F5 xem bằng mắt trên cửa sổ thật (chủ dự án xem); ô lọc tự vẽ hiện trống trong ảnh `DrawToBitmap` sau khi đổi lựa chọn — giới hạn của cách
    chụp (ô Mã hiệu không đổi cũng trống), cần xem trên cửa sổ thật.
- **Sửa thêm (chủ dự án duyệt 2026-11-23):** lỗi có từ trước — hộp xem trước nhập Excel **không hiện dòng nào khi tệp không có dòng lỗi**
  (`ImportPreviewDialog` chỉ đặt `RowCount` trong `Filter()`, mà `Filter()` chỉ chạy khi ô "Chỉ hiện dòng lỗi" đổi trạng thái). Sửa: gọi `Filter()`
  trong hàm dựng (`Pages/DeviceDialogs.cs`). Test mới `Import_preview_lists_every_row_when_the_file_has_no_errors`; build 0 cảnh báo, test 340/340 đạt;
  ảnh harness: tệp 3 dòng hợp lệ hiện đủ 3 dòng.

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
