# GD-02c — Tab Kênh: thêm / sửa / xoá kênh, lọc theo thiết bị, đánh số kênh từ 0 — 2026-11-21

Trạng thái: Chờ kiểm tra (chủ dự án duyệt 2026-11-21 "Duyệt, làm luôn", gồm đánh số kênh từ 0; Claude làm xong cùng ngày, chưa commit)
Loại: Tính năng (giao diện, dữ liệu mẫu)
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-giao-dien-server.md` mục 5.1 / 5.2, phiếu `GD-02b-hoan-thien-giao-dien-thiet-bi.md` (làm trước, chưa commit).

## Bối cảnh
Chủ dự án yêu cầu 2026-11-21: "trong bảng kênh cũng cho phép thêm sửa xoá, lọc theo thiết bị". Trả lời câu hỏi cùng ngày:

| Câu hỏi | Chủ dự án chốt |
|---|---|
| Thêm kênh được thêm gì | Chọn DI / DO + số kênh bất kỳ, **giới hạn theo thông số thiết bị**: ADAM-6060 có 6 DI, 6 DO, **số kênh 0–5**, chọn 6 ⇒ báo sai |
| Thiết bị mới | **Không tạo kênh nào** (thêm dần như CMS cũ) |
| Xoá kênh | **Xoá hẳn** (có hộp xác nhận nêu ảnh hưởng) |
| Lọc theo thiết bị | **Ô chọn (combobox) thiết bị** |

**Thay đổi quyết định cũ:** kế hoạch mục 5.1 ("kênh tự sinh theo hồ sơ — bỏ Thêm Input/Output") không còn đúng: kênh do người dùng thêm / xoá,
hồ sơ chỉ giới hạn dải số kênh.

## Yêu cầu / tiêu chí nghiệm thu
1. **Đánh số kênh từ 0 trên toàn bộ trang** (theo ví dụ "0–5" của chủ dự án; khớp nhãn DI0–DI5 / DO0–DO5 in trên ADAM-6060 và `ioindex` của CMS cũ):
   hiện "DI0 … DI5", cột Kênh, chip kênh, Excel (cột Số kênh), mẫu tên `{n}`. Bản sao CSDL cũ: bỏ `+ 1` khi đọc `ioindex`.
   Tệp Excel xuất trước thay đổi này (đánh từ 1) nhập lại sẽ lệch một kênh — chỉ có ở máy dev, chấp nhận.
2. **Thêm kênh** (nút "+ Thêm kênh" trên tab Kênh, phím Ctrl+N khi ở tab Kênh): hộp gọn — Thiết bị, Loại DI / DO, **Từ số – Đến số** (thêm một hoặc
   nhiều kênh một lần; mặc định số trống nhỏ nhất), Tên (mẫu `{kind}{n}`, mặc định "DI0"…), NO / NC, Vùng. Hiện dải hợp lệ theo hồ sơ ("ADAM-6060: DI 0–5").
   Kiểm ở nơi cài `IDeviceCatalog` (không ở form): thiết bị không có / đã xoá, **số kênh ngoài dải hồ sơ ⇒ lỗi**, trùng kênh đã có ⇒ lỗi; nguyên khối.
3. **Sửa kênh**: giữ như hiện tại (tên theo mẫu, NO / NC, vùng; nhiều kênh một lần); thêm nút "Sửa" trên thanh lệnh tab Kênh.
4. **Xoá kênh** (nút đỏ "Xoá", phím Del, menu chuột phải): hộp xác nhận "Xoá n kênh?" + tên 5 kênh đầu + ảnh hưởng (số kênh đang gắn vùng) +
   ghi rõ **xoá hẳn, không khôi phục được**; Enter không xoá. Xoá hẳn khỏi danh mục.
5. **Thiết bị mới không có kênh** (thêm một, thêm hàng loạt, nhân bản, nhập Excel). Khung kênh dưới lưới thiết bị: thiết bị chưa có kênh ⇒ dòng
   "Chưa có kênh — thêm ở tab Kênh" + nút "Thêm kênh" mở hộp thêm cho thiết bị đó. Dữ liệu mẫu có sẵn vẫn có kênh.
6. **Lọc theo thiết bị**: ô chọn thiết bị trên thanh lọc tab Kênh (mục đầu "Tất cả", sắp theo tên; tên trùng thì kèm mã). "Xem kênh" ở tab Thiết bị
   chọn thiết bị trong ô này (thay cho gõ mã vào ô tìm). Cột Số DI / Số DO (GD-02b) phản ánh kênh thật sau thêm / xoá.
7. **Nhập Excel**, sheet Kênh: kênh chưa có (trong dải hồ sơ) ⇒ **Thêm mới**; ngoài dải ⇒ lỗi; không xoá kênh vắng trong tệp (như thiết bị).
8. `IDeviceCatalog` thêm: `AddChannelsAsync`, `DeleteChannelsAsync`, `PreviewDeleteChannels` (ảnh hưởng); `DeviceIssue.ChannelDuplicate`;
   `ChannelInvalid` đổi chữ thành "số kênh ngoài dải của thiết bị". Nguồn chỉ đọc (CMS cũ) ⇒ `ReadOnlySource`.
9. Chữ mới đủ VI + EN; test: thêm trong / ngoài dải (6 ⇒ lỗi), trùng, nguyên khối, xoá + ảnh hưởng, thiết bị mới không kênh, nhập Excel thêm kênh,
   lọc theo thiết bị, đánh số từ 0 (hiển thị, Excel, CMS cũ), giả lập mẫu chỉ đổi kênh đang có.

## Được sửa — CHỈ các tệp này
- `src/Server/CmsAlarmNext.Server.Ui/Data/Devices.cs`, `Pages/DevicesPage.cs`, `Pages/DeviceDialogs.cs`, `Controls/UiControls.cs`,
  `Devices/DeviceWorkbook.cs`, `Devices/DeviceBatchGenerator.cs` (chỉ nếu mẫu `{n}` cần), `Localization/DeviceFormat.cs`,
  `Resources/Strings.resx`, `Resources/Strings.en-US.resx`
- `src/Server/CmsAlarmNext.Server/Demo/DemoDeviceCatalog.cs`, `Demo/README.md`, `Legacy/LegacyDeviceCatalog.cs`, `Legacy/LegacyDeviceMapper.cs`
- `tests/CmsAlarmNext.Server.Ui.Tests/**`
- `docs/Ke-hoach-giao-dien-server.md` — chỉ thêm ghi chú ở mục 5.1 trỏ sang phiếu này.
- `docs/tasks/GD-02c-kenh-them-xoa-loc-thiet-bi.md` — Kết quả và trạng thái.

## Không được
- Mở socket / kết nối CSDL / thiết bị; ghi vào bản sao CSDL cũ; đổi ID `Guid`; commit khi chủ dự án chưa yêu cầu; push.
- Sửa `CLAUDE.md`, lộ trình, `docs/tasks/README.md`; dừng các bản Server chủ dự án đang mở.

## Bẫy liên quan
- Tệp CRLF: không dùng `sed -i` của Git Bash (làm mất CR); kiểm "0 dòng LF" sau khi sửa.
- `bin\Debug` / `bin\Release` bị bản Server đang chạy khoá ⇒ `--artifacts-path` ra thư mục tạm.
- Trong `OnLoad` form chưa hiện ⇒ `Control.Visible` của control con = false (GD-02b bài học 2).
- Lưới ảo dựng lại mỗi giây: thao tác theo khoá kênh (thiết bị, loại, số), không theo chỉ số dòng.

## Tự kiểm
- `dotnet build` (0 cảnh báo) + `dotnet test` xanh (`--artifacts-path`).
- Dựng ẩn và chụp: tab Kênh (thanh lệnh mới, ô chọn thiết bị), hộp Thêm kênh (VI / EN, có lỗi số 6), hộp Xoá kênh, khung kênh của thiết bị chưa có kênh.
- Không kiểm được: DPI 150 %, thiết bị thật.

## Kết quả (2026-11-21, Claude)

**Đã làm:**
- **Hợp đồng** (`Data/Devices.cs`): `ChannelDraft`, `ChannelKey`, `ChannelDeleteImpact`; `IDeviceCatalog.AddChannelsAsync` / `PreviewDeleteChannels` /
  `DeleteChannelsAsync`; `DeviceIssue.ChannelDuplicate`, `ChannelNotFound` (sửa kênh không còn — trước dùng `ChannelInvalid`); `ChannelRecord.Index` đếm từ 0.
- **Danh mục mẫu** (`DemoDeviceCatalog`): thêm kênh nguyên khối (thiết bị đã xoá ⇒ `NotFound`, ngoài 0 … số kênh − 1 ⇒ `ChannelInvalid`, trùng đã có / trong lô ⇒
  `ChannelDuplicate`, tên trống ⇒ "DI0"); xoá hẳn (thiếu một kênh ⇒ không xoá gì); thiết bị mới (thêm, hàng loạt, nhân bản, nhập) **không có kênh**;
  nhập Excel thêm kênh chưa có trong dải; đổi hồ sơ bỏ kênh ngoài dải mới; giả lập chỉ đổi kênh DI đang có; dữ liệu mẫu đánh số 0–5.
- **CMS cũ** (`LegacyDeviceMapper`): số kênh = `ioindex` (bỏ `+ 1`); thêm / xoá kênh ⇒ `ReadOnlySource`.
- **Tab Kênh** (`DevicesPage`): hàng lệnh "+ Thêm kênh" (nút chính) / Sửa / Xoá (đỏ) + ô tìm bên phải; hàng lọc **ô chọn thiết bị** ("Tất cả" + thiết bị theo tên,
  tên trùng kèm mã; giữ lựa chọn khi danh mục đổi) / địa điểm / loại / walk test; phím Ctrl+N, F2, Del; menu chuột phải Thêm / Sửa / Xoá / Đến thiết bị;
  "Xem kênh" chọn thiết bị trong ô lọc.
- **Hộp** (`DeviceDialogs.cs`): `ChannelAddDialog` (thiết bị, DI / DO, NO / NC, Từ số – Đến số, tên theo mẫu `{kind}{n}`, vùng; gợi ý số trống nhỏ nhất;
  dòng "ADAM-6060: DI 0–5. Đã có: DI0, DI1"; Đến < Từ hoặc > 256 kênh ⇒ tắt nút; lỗi danh mục hiện theo kênh "DI6: Số kênh: ngoài dải của thiết bị");
  `DeleteChannelsDialog` ("Xoá n kênh?", tên 5 kênh đầu, ảnh hưởng vùng / luật, "Xoá hẳn, không khôi phục được…", nút đỏ, Enter không xoá).
- **Khung kênh** dưới lưới thiết bị: thiết bị chưa có kênh ⇒ "Thiết bị chưa có kênh." + nút "+ Thêm kênh" (mở hộp cho đúng thiết bị); không dựng lại mỗi nhịp.
- Chữ VI / EN: 24 khoá mới (`Dev_AddChannel`, `Dev_AllDevices`, `ChanAdd_*`, `ChanDel_*`, `Op_ChannelAdd/Delete`, …); sửa `DevIssue_ChannelInvalid`,
  `Dev_ChannelsByProfile` ("Hồ sơ: tối đa 6 DI + 6 DO — thêm kênh ở tab Kênh" — form thiết bị không còn ghi "tự sinh").
- Kế hoạch giao diện mục 5.1: thêm ghi chú "Thay bởi GD-02c".
- **Chỉnh thêm (thấy khi chụp):** khi có chip "Chưa rõ" (thiết bị mới; mọi thiết bị khi đọc CSDL cũ) hàng chip bị xuống dòng ở cửa sổ 1280 px ⇒ ô lọc địa điểm / loại
  130 / 100 px, chip Mất kết nối / Đã tắt / Chưa rõ giữ chỗ 2 chữ số (Tất cả / Đang kết nối: 3), "Hiện thiết bị đã xoá" → "Hiện đã xoá" (EN "Show deleted").

**Kiểm:**
- Build 0 cảnh báo / 0 lỗi; test Infrastructure 13/13, Server.Ui **133/133**: thêm `ChannelManagementTests.cs` (12 test: 0–5 được / 6 và −1 lỗi, nguyên khối + trùng,
  thiết bị đã xoá, xoá hẳn + ảnh hưởng + thêm lại là kênh mới, xoá / sửa kênh không còn, nguồn chỉ đọc, nhập Excel thêm kênh / ngoài dải, giả lập với thiết bị
  ít / không kênh, số từ 0 trên màn hình + Excel, hộp Thêm kênh gợi ý số trống + tên theo mẫu + chặn Đến < Từ / quá 256, lọc theo thiết bị + thiết bị mới,
  khung kênh trống không dựng lại mỗi nhịp); sửa 3 test khẳng định hành vi cũ (thiết bị mới tự có kênh, `ioindex + 1`, "Xem kênh"); hai hộp mới vào test
  "không còn khoá thô" VI / EN.
- Dựng ẩn + vẽ ảnh ở VI / EN (1 040 px): tab Kênh lọc 1 thiết bị ("12 / 1.428 kênh", DI0…DO5), hộp Thêm kênh với dải 5–6 ⇒ "DI5 … đã có kênh này",
  "DI6 … ngoài dải của thiết bị", hộp Xoá kênh, khung kênh trống của thiết bị mới (Số DI / Số DO = 0), hàng chip 5 chip một dòng ở cả VI và EN.
- 0 dòng LF trong các tệp đã sửa; `git diff` chỉ chạm tệp trong mục "Được sửa".

**Chưa kiểm / lưu ý:**
- Chưa mở bằng `ShowDialog` thật trên màn hình (bản chạy thử bị cửa sổ khác che; chỉ dựng ẩn + vẽ ảnh — ô chọn trong ảnh hiện trắng là do cách vẽ ẩn).
- Tệp Excel xuất trước thay đổi (kênh đánh từ 1) nhập lại sẽ lệch một kênh; DI6 / DO6 cũ sẽ báo "ngoài dải".
- Kênh xoá rồi vẫn có thể còn được tham chiếu ở dữ liệu khác khi có lõi thật (sự kiện, luật, bản đồ) — bản mẫu chỉ đếm vùng / luật mẫu; xử lý tham chiếu
  là việc của G1-A2 / G1-A3.
- `DevicesPage.SelectDevices` đổi từ `private` sang `internal` (test dùng).

**Commit:** `c53d55f` trên nhánh `main` (gộp chung với GD-02b — hai phiếu sửa cùng tệp), 2026-11-21, theo yêu cầu chủ dự án. Chưa push.
