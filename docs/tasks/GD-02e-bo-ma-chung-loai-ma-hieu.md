# GD-02e — Bỏ Mã thiết bị; thêm Chủng loại; "Loại" thành "Mã hiệu" — 2026-11-22

Trạng thái: Chờ kiểm tra (chủ dự án yêu cầu 2026-11-22, chọn "Bỏ hẳn Mã"; Claude làm xong cùng ngày, chưa commit — chờ chủ dự án yêu cầu)
Loại: Giao diện + luật danh mục mẫu
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-giao-dien-server.md` mục 5, phiếu `GD-02b`, `GD-02c`, `GD-02d`.

## Bối cảnh
Chủ dự án yêu cầu 2026-11-22: "Trong giao diện thiết bị thay mã thiết bị thành chủng loại, loại thành mã hiệu; chủng loại chính là Line
trong project cũ". Khảo sát `cms_alarm_x64`:
- **Line** có "Loại thiết bị" (`tblline.devicetype`, enum `DeviceType`: ADAM60XX, ADAM50XX, ADAM40XX, DVR, OSM_SERVER, REDSCAN, CP, DAHUA,
  USB_RELAY, LILIN_SMART_IO, KORENIX, SOYAL_AR727CM, STEK_CONTROLLER_VH1.2, YOTTA1860, EBYTE4040, RISCO) ⇒ **Chủng loại**.
- **Thiết bị** có "Mã hiệu" (`tbldevice.devicemodel`: Adam6060, Adam6050…) ⇒ **Mã hiệu** (CMS Next đang gọi "Loại", `ProfileId`).
- CMS cũ không có mã thiết bị; CMS Next đang có "Mã" bắt buộc, không trùng, làm khoá nhập Excel.
Chủ dự án chọn **bỏ hẳn Mã**: thiết bị nhận diện bằng **địa chỉ IP + cổng + Unit ID** (đã là duy nhất — luật "địa chỉ trùng" có sẵn;
giống CMS cũ: Line = IP). Đánh đổi đã nêu: đổi IP qua Excel thành thiết bị mới.

## Yêu cầu / tiêu chí nghiệm thu
1. **Bỏ Mã** khỏi model (`DeviceDraft.Code`, `DeviceImportRow.Code`, `ChannelImportRow.DeviceCode`), lỗi `CodeRequired` / `CodeDuplicate` /
   `CodeOfDeletedDevice`, trường `DeviceField.Code`, khung sửa, hộp thêm / thêm hàng loạt, Excel, tìm kiếm, nhật ký thao tác (ghi tên + địa chỉ).
2. **"Loại" → "Mã hiệu"** (EN "Model"): cột lưới, khung sửa, hộp thêm hàng loạt, tiêu đề cột Excel, câu lỗi "mã hiệu không hỗ trợ".
3. **Chủng loại** (EN "Category"): `DeviceProfile.Category` — suy ra từ mã hiệu, không lưu riêng (ADAM-6060 → ADAM60XX, tên như CMS cũ).
   - Lưới: cột "Chủng loại" ngay trước "Mã hiệu", sắp xếp được, có trong "Chọn cột".
   - Khung sửa và Thêm hàng loạt: hàng "Chủng loại | Mã hiệu" thay hàng "Mã | Loại"; chọn chủng loại ⇒ ô mã hiệu chỉ còn mã hiệu của chủng loại đó
     (như CMS cũ: chọn loại thiết bị của Line rồi mới chọn mã hiệu). Đổi mã hiệu: cổng đang là mặc định của mã hiệu cũ thì đổi theo (như trước).
4. **Bản sao CSDL cũ** (`--legacy-db`, chỉ đọc): đọc thêm `tblline.devicetype`. Mã hiệu chưa hỗ trợ ⇒ catalog khai báo thêm mã hiệu đó
   (0 DI / 0 DO) với chủng loại lấy theo loại thiết bị của Line ⇒ cột Chủng loại vẫn có chữ.
5. **Excel**:
   - Sheet Thiết bị: bỏ cột Mã; bắt buộc cột IP. Dòng khớp thiết bị đang có theo IP + cổng + Unit (cột Cổng / Unit thiếu hoặc trống ⇒ cổng mặc định
     của mã hiệu (502), Unit 1). Hai dòng cùng địa chỉ ⇒ lỗi "trùng trong tệp". Địa chỉ chưa có ⇒ thêm mới.
   - Sheet Kênh: cột "Mã thiết bị" thay bằng IP, Cổng, Unit (Cổng / Unit tuỳ chọn, mặc định 502 / 1).
   - Hộp xem trước: cột "Mã" thành "Thiết bị", hiện địa chỉ `IP:cổng / unit`.
   - Tệp xuất trước GD-02e không nhập lại được (sheet Kênh không có cột IP) — báo thiếu cột, xuất lại.
6. **Thêm hàng loạt**: bỏ "Mẫu mã"; tạo hơn một thiết bị thì **mẫu tên** phải có `{n}` (lỗi mới `NameTemplateNeedsNumber`); bảng xem trước bỏ cột Mã.
7. **Nhân bản**: IP tự tăng một (không còn mã).
8. **Mẫu tên kênh**: bỏ `{device}` (mã); mặc định hộp Sửa kênh "{name} {kind}{n}".
9. **Tìm kiếm**: ô tìm "tên, IP"; tab Kênh gõ đúng một IP ⇒ chỉ kênh của thiết bị có IP đó (không lẫn .3 với .33). Tên trùng nhau: nhãn kèm IP thay mã.
10. Tiêu đề hộp sửa: "Sửa thiết bị {tên}".

## Được sửa — CHỈ các tệp này
- `src/Server/CmsAlarmNext.Server.Ui/Data/Devices.cs`
- `src/Server/CmsAlarmNext.Server.Ui/Devices/DeviceBatchGenerator.cs`, `Devices/DeviceWorkbook.cs`
- `src/Server/CmsAlarmNext.Server.Ui/Localization/DeviceFormat.cs`
- `src/Server/CmsAlarmNext.Server.Ui/Pages/DevicesPage.cs`, `Pages/DeviceDialogs.cs`, `Pages/DeviceEditorPanel.cs`, `Pages/DeviceEditorDialog.cs`,
  `Pages/ProfilePicker.cs` (mới — cặp ô Chủng loại → Mã hiệu dùng chung)
- `src/Server/CmsAlarmNext.Server.Ui/Resources/Strings.resx`, `Strings.en-US.resx`
- `src/Server/CmsAlarmNext.Server/Demo/DemoDeviceCatalog.cs`, `Legacy/LegacyDeviceMapper.cs`, `Legacy/LegacyDeviceCatalog.cs`
- `tests/CmsAlarmNext.Server.Ui.Tests/*` — test thiết bị / Excel / thêm hàng loạt / bản sao CSDL cũ / kênh liên quan
- `docs/Ke-hoach-giao-dien-server.md` (ghi chú quyết định GD-02e ở mục 5), `docs/reviews/2026-11-22-bo-ma-thiet-bi/` (mới: `scope.md`, `ledger.md`)
- docs/tasks/GD-02e-bo-ma-chung-loai-ma-hieu.md — người triển khai chỉ ghi Kết quả và trạng thái.

## Không được
- Đổi luật địa chỉ trùng / walk test / kênh ngoài phạm vi trên; thêm / nâng gói; ghi CSDL; commit khi chủ dự án chưa yêu cầu; push.

## Bẫy liên quan
- Luật trong `DemoDeviceCatalog` chỉ để xem giao diện — không phải đặc tả (ghi chú đầu tệp).
- Địa chỉ so sánh nguyên văn chuỗi IP (như luật cũ `SameAddress`).
- `MaterialSkinManager` / nút ảnh + chữ AutoSize (`UiIcons`) — kiểm bằng ảnh.
- Tệp `.cs` / `.md` CRLF (Write tạo LF ⇒ đổi), `.resx` CRLF + BOM; không dùng `sed -i` thay chữ trên tệp CRLF.
- Chạy thử: `--no-db` (bản mẫu); không bấm đổi ngôn ngữ trên máy chủ dự án (tệp sở thích dùng chung).

## Tự kiểm
- `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test CmsAlarmNext.sln`.
- Test mới / sửa: nhập Excel khớp theo địa chỉ (cập nhật, thêm, trùng trong tệp, cổng / unit mặc định), sheet Kênh theo IP, thêm hàng loạt mẫu tên,
  bản sao CSDL cũ có chủng loại theo Line, cặp ô Chủng loại → Mã hiệu.
- Ảnh harness: trang Thiết bị (cột Chủng loại / Mã hiệu), khung sửa, Thêm hàng loạt — VI và EN.

## Kết quả — người triển khai ghi
- Tệp đã sửa:
  - Ui: `Data/Devices.cs` (bỏ `Code` ở `DeviceDraft` / `DeviceImportRow`, `ChannelImportRow` theo IP + cổng / unit tuỳ chọn, `DeviceProfile.Category`,
    `DeviceAddress` mới, bỏ 3 lỗi mã + `DeviceField.Code`), `Devices/DeviceBatchGenerator.cs` (bỏ mẫu mã / `NextCode` / `{device}`; lỗi mới
    `NameTemplateNeedsNumber`), `Devices/DeviceWorkbook.cs` (bỏ cột Mã; bắt buộc IP; sheet Kênh: IP, Cổng, Unit), `Localization/DeviceFormat.cs`,
    `Pages/ProfilePicker.cs` (mới), `Pages/DeviceEditorPanel.cs`, `Pages/DeviceEditorDialog.cs`, `Pages/DeviceDialogs.cs`, `Pages/DevicesPage.cs`
    (cột Chủng loại; độ rộng: STT 5, Tên 17, Chủng loại 10, Số DI / DO 6), resx VI / EN (bỏ 7 khoá mã, đổi `BulkError_CodeTemplateNeedsNumber` → `BulkError_NameTemplateNeedsNumber`, thêm `DevCol_category`,
    `Field_Category`, đổi chữ 10 khoá).
  - Server: `Demo/DemoDeviceCatalog.cs` (luật + nhập Excel khớp theo địa chỉ, `ResolveAddress`; nhật ký ghi tên + địa chỉ),
    `Legacy/LegacyDeviceMapper.cs` (đọc `devicetype`, `LineCategory`, khai báo mã hiệu chưa hỗ trợ), `Legacy/LegacyDeviceCatalog.cs`.
  - Test: `DemoDeviceCatalogTests`, `DeviceBatchGeneratorTests`, `DeviceWorkbookTests`, `DevicesPageCompletionTests`, `DevicesPageTests`,
    `LegacyDeviceCatalogTests`, `ChannelManagementTests`, `ProfilePickerTests` (mới).
  - Tài liệu: `docs/Ke-hoach-giao-dien-server.md` (ghi chú mục 5.1, Q-UI1), hồ sơ review `docs/reviews/2026-11-22-bo-ma-thiet-bi/`.
- Thêm ngoài mô tả ban đầu (nhỏ, cùng phạm vi tệp): nhập Excel **không ghi cổng / unit** ⇒ nếu đúng một thiết bị đang có IP đó thì khớp thiết bị đó
  (tránh tạo thiết bị thứ hai cùng IP khi thiết bị dùng cổng khác 502); không thì cổng mặc định của mã hiệu, unit 1.
- Đã kiểm / kết quả:
  - `dotnet build CmsAlarmNext.sln` (artifacts trong scratchpad) 0 cảnh báo, 0 lỗi. `dotnet test CmsAlarmNext.sln`: Core 59/59,
    Infrastructure 68/68 (không đặt `CMSNEXT_TEST_DB*`), Server.Ui 198/198.
  - Test mới / sửa: khớp nhập theo địa chỉ (không đổi / cập nhật / thêm, khoá preview = địa chỉ), không ghi cổng vẫn khớp thiết bị cổng 503 và
    ghi rõ cổng khác ⇒ thiết bị mới, trùng địa chỉ trong tệp, thiếu IP, mã hiệu lạ, kênh trùng trong tệp, địa chỉ của thiết bị đã xoá ⇒ thêm mới;
    sheet Kênh theo IP / Cổng (thiếu Unit ⇒ null); tệp cũ có "Mã thiết bị" ⇒ báo thiếu cột; mẫu tên cần `{n}`; `LineCategory` (0, 6, 15, 16, −1);
    mã hiệu chưa hỗ trợ lấy chủng loại theo Line; `ProfilePicker` (lọc theo chủng loại, `Select` không phát sự kiện, đổi cổng theo mã hiệu trong
    khung sửa); lưới: Chủng loại ngay trước Mã hiệu, tiêu đề VI, ô "ADAM60XX".
  - Ảnh harness (dữ liệu mẫu, 1280 px): trang Thiết bị VI / EN (cột Chủng loại / Mã hiệu đủ chữ, STT không bị cắt), khung Thêm thiết bị VI / EN
    (hàng "Chủng loại | Mã hiệu", không còn ô Mã), Thêm hàng loạt VI / EN (không còn Mẫu mã, bảng xem trước Tên / IP / Kiểm tra).
    Lần chụp đầu thấy "STT" cắt thành "S…" rồi "Chủng loại" bị cắt ⇒ đã chỉnh độ rộng cột. Tệp sở thích ngôn ngữ không đổi.
- Chưa kiểm / lý do:
  - Đọc bản sao CSDL cũ thật (`--legacy-db`) với cột `devicetype` — không có mật khẩu CSDL trên phiên này; câu SELECT theo lược đồ
    `cms_alarm_x64/schema/postgres/001_schema.sql` (`devicetype integer DEFAULT 0`). Test tích hợp `CMSNEXT_LEGACY_DB` chưa chạy.
  - Chưa bấm thật trên cửa sổ (đổi chủng loại, nhân bản, nhập / xuất Excel qua hộp chọn tệp); chưa đo DPI 150 %.
  - `.\build.ps1 -ChecksOnly`: repo chưa có `build.ps1`; khoá VI / EN do `LocalizationTests` kiểm.

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
