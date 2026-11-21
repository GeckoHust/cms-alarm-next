# GD-02b — Hoàn thiện giao diện trang Thiết bị (bản mẫu) — 2026-11-21

Trạng thái: Chờ kiểm tra (chủ dự án duyệt 2026-11-21 "Duyệt, làm luôn": Q1–Q3 theo đề xuất; Claude làm xong 2026-11-21, chưa commit)
Loại: Tính năng (giao diện, dữ liệu mẫu)
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-giao-dien-server.md` mục 5 (5.2, 5.3), mục 15 (kết quả GD-02, phần "Chưa kiểm / chưa làm").

## Bối cảnh
Chủ dự án chọn hướng C (2026-11-21): hoàn thiện giao diện trang Thiết bị trước khi nối CSDL / Device Gateway.
Claude chạy bản mẫu (dữ liệu mẫu, build ra thư mục tạm, không mở kết nối) và xem bằng mắt cả VI và EN. Thấy được:

| # | Hiện tượng (đã thấy khi chạy) | Nguyên nhân (đã đọc code) |
|---|---|---|
| L1 | Đổi sang EN: tab "Thiết bị" vẫn hiện "Thiết bị" (tab "Kênh" đổi đúng thành "Channels") | `TabHeader.OnTextChanged` chỉ đổi kích thước; "Thiết bị" và "Devices" rộng như nhau ⇒ không vẽ lại. Test hiện kiểm thuộc tính `Text` nên không bắt được |
| L2 | Ô "Mọi địa điểm", "Mọi loại", "Hiện thiết bị đã xoá" nhảy ngang mỗi khi số trên chip đổi (9 → 12 → 22…) | Chip và bộ lọc chung một `FlowLayoutPanel` tự co giãn theo chữ |
| L3 | Chip kênh hiện lặp: "DO4 DO4 · Mức 0" | Tên kênh mặc định trùng mã kênh |
| L4 | Dữ liệu mẫu: số thiết bị mất kết nối tăng dần (9 → 28 sau ~3 phút); thiết bị có lại kết nối nhưng kênh vẫn "Chưa rõ" | `DemoDeviceCatalog.SimulateTick` lật ngẫu nhiên một thiết bị (đa số đang kết nối ⇒ trôi về ~50 % mất); khi có lại không đọc lại giá trị kênh |
| L5 | Thêm / Sửa **một** thiết bị: điền xong form, bấm Lưu mới hỏi đăng nhập. Thêm / Sửa **hàng loạt**: hỏi ngay khi mở | Hai luồng gọi `RequireActor` ở hai thời điểm khác nhau |
| L6 | Hộp "Thêm hàng loạt" vẫn kiểu cũ (nhãn căn trái, không nhóm), khác hộp Thêm thiết bị bản gọn; xem trước chỉ liệt kê, không báo trùng mã / trùng địa chỉ — bấm Tạo mới biết lỗi | `IDeviceCatalog` không có thao tác kiểm trước khi tạo |
| L7 | Tab Kênh: không sắp xếp theo cột, không lọc theo địa điểm, không có menu chuột phải; tiêu đề "NO / NC" xuống hai dòng | Chưa làm ở GD-02 |
| L8 | Cột đã chọn, ẩn / hiện khung kênh, cột sắp xếp mất khi mở lại chương trình | `UiPreferences` chỉ lưu ngôn ngữ |

## Yêu cầu / tiêu chí nghiệm thu
1. **L1:** đổi VI ↔ EN thì mọi tab đầu trang vẽ lại đúng chữ. Test: `TabHeader` đổi chữ cùng độ rộng vẫn gọi vẽ lại.
2. **L2:** chip trạng thái bên trái, bộ lọc neo bên phải (hoặc chip có độ rộng tối thiểu đủ 4 chữ số) — số đổi không làm bộ lọc dịch chuyển;
   chip "Chưa rõ" xuất hiện / biến mất không làm hàng xuống dòng khi cửa sổ ≥ 1280 px.
3. **L3:** tên kênh rỗng hoặc trùng mã kênh ⇒ chip chỉ hiện "DO4 · Mức 0". Tab Kênh giữ nguyên cột Tên.
4. **L4 (dữ liệu mẫu):** thiết bị mất kết nối tự có lại sau 3–10 nhịp; tỉ lệ mất kết nối dao động quanh mức ban đầu (~5–10 %), không trôi;
   có lại kết nối ⇒ kênh có lại giá trị. Test bằng `FakeTimeProvider`/số nhịp cố định: sau 2 000 nhịp tỉ lệ mất < 20 %.
5. **L5:** mọi thao tác ghi hỏi đăng nhập **khi mở** hộp thoại (không để người dùng điền xong mới bị từ chối); trước khi ghi vẫn kiểm lại phiên
   như hiện tại (fail-closed, phiên có thể hết khi hộp đang mở).
6. **L6:**
   - `IDeviceCatalog` thêm `IReadOnlyList<(int Position, DeviceProblem Problem)> ValidateCreate(IReadOnlyList<DeviceDraft> drafts)` — chỉ đọc,
     cùng luật với `CreateManyAsync` (mã trùng / trùng trong danh sách, địa chỉ trùng, giá trị sai). Cài ở `DemoDeviceCatalog` (dùng chung hàm kiểm với
     `CreateManyAsync`, không chép luật) và `LegacyDeviceCatalog` (mọi dòng ⇒ `ReadOnlySource`).
   - Hộp Thêm hàng loạt: bố cục như hộp Thêm thiết bị (nhóm Thông tin / Kết nối / Vị trí, nhãn căn phải); thêm Port / Unit / Chu kỳ đọc (mặc định theo hồ sơ);
     lưới xem trước có cột **Trạng thái** (Mới / Lỗi + lý do), tự cập nhật khi gõ; còn lỗi thì nút tạo tắt; nút ghi số lượng "Tạo 11 thiết bị".
   - Hộp Sửa hàng loạt và Sửa kênh: cùng bố cục gọn.
7. **L7:** tab Kênh sắp xếp theo cột (giữ dòng đang chọn khi dữ liệu sống cập nhật), lọc theo địa điểm, menu chuột phải
   (Sửa kênh, Đến thiết bị); "Xem kênh" ở tab Thiết bị lọc đúng thiết bị đó; tiêu đề cột không xuống dòng ở VI và EN.
8. **L8:** lưu vào `%LocalAppData%\CMSAlarmNext\server-ui.json` (tệp sở thích đã có): cột hiển thị, cột + chiều sắp xếp, ẩn / hiện khung kênh của trang Thiết bị.
   Tệp cũ chỉ có `Language` vẫn đọc được; giá trị lạ (tên cột không tồn tại) bỏ qua.
9. Chữ mới có đủ VI + EN; `LocalizationTests` xanh.

## Cần chủ dự án chốt (đề xuất của Claude in đậm)
| # | Câu hỏi | Đề xuất |
|---|---|---|
| Q1 | Nút "Thêm ▾" dễ nhầm với "+ Thêm thiết bị" (tiếng Việt "Thêm" vừa là *add* vừa là *more*) | **Đổi thành "Khác ▾"** (EN giữ "More ▾") |
| Q2 | Nhập CSV (kế hoạch 5.2 ghi "Excel / CSV", GD-02 mới làm `.xlsx`) | **Không làm** — CSV một sheet, không mang được sheet Kênh; Excel đã đủ và đã có xuất → sửa → nhập lại. Nếu cần: chỉ sheet Thiết bị, UTF-8, tự nhận `,` / `;` |
| Q3 | Thêm `ValidateCreate` vào `IDeviceCatalog` (mục 5.3 ghi "không đổi `IDeviceCatalog`" cho đợt thiết kế lại) | **Đồng ý** — chỉ thêm thao tác đọc; bản thật (UseCase) cũng cần cho WPF |

## Được sửa — CHỈ các tệp này
- `src/Server/CmsAlarmNext.Server.Ui/Controls/UiControls.cs`, `Controls/UiGrid.cs`
- `src/Server/CmsAlarmNext.Server.Ui/Pages/DevicesPage.cs`, `Pages/DeviceDialogs.cs`, `Pages/DeviceEditorDialog.cs`, `Pages/DeviceEditorPanel.cs`
- `src/Server/CmsAlarmNext.Server.Ui/Data/Devices.cs` (chỉ thêm `ValidateCreate`)
- `src/Server/CmsAlarmNext.Server.Ui/Preferences/UiPreferences.cs`
- `src/Server/CmsAlarmNext.Server.Ui/Resources/Strings.resx`, `Resources/Strings.en-US.resx`
- `src/Server/CmsAlarmNext.Server/Demo/DemoDeviceCatalog.cs`, `src/Server/CmsAlarmNext.Server/Legacy/LegacyDeviceCatalog.cs`
- `tests/CmsAlarmNext.Server.Ui.Tests/**`
- `docs/tasks/GD-02b-hoan-thien-giao-dien-thiet-bi.md` — chỉ ghi Kết quả và trạng thái.

## Không được
- Đổi luật nghiệp vụ, kiểu dữ liệu khác trong `IDeviceCatalog`, ID `Guid` (đổi sang `long` là việc của G1-A2).
- Mở socket / kết nối CSDL / thiết bị; dò thiết bị trên mạng (Q-UI3); chọn địa điểm / khu vực / vùng từ danh mục (GD-03).
- Sửa `CLAUDE.md`, lộ trình, `docs/tasks/README.md`, kế hoạch giao diện; commit khi chủ dự án chưa yêu cầu; push.
- Đóng / dừng các bản Server chủ dự án đang mở.

## Bẫy liên quan
- `MaterialSkinManager` (ReaLTaiizor) tô lại `BackColor` control thường khi thêm form / đổi theme — đặt lại màu sau `ApplySkin` (kế hoạch mục 14).
- `Label.UseMnemonic` mặc định coi `&` là phím tắt — nhãn dữ liệu đặt `false`.
- Lưới ảo dựng lại mỗi giây: giữ chọn / cuộn (`RestoreSelection`); thao tác hàng loạt lấy Id, không lấy chỉ số dòng.
- Sự kiện tĩnh `UiText.CultureChanged` giữ form sống — huỷ đăng ký khi đóng hộp thoại.
- Hai bản Server của chủ dự án đang chạy khoá `src/Server/CmsAlarmNext.Server/bin/Debug` ⇒ build / test cấu hình Debug lỗi chép tệp:
  tự kiểm bằng `-c Release` hoặc build ra thư mục tạm, không dừng tiến trình của chủ dự án.

## Tự kiểm
- `dotnet build CmsAlarmNext.sln -c Release` (cảnh báo là lỗi) + `dotnet test CmsAlarmNext.sln -c Release` xanh.
- Chạy bản mẫu (build ra thư mục tạm), chụp cửa sổ ở VI và EN: tab Thiết bị / Kênh, hộp Thêm, Thêm hàng loạt (có dòng trùng), Sửa hàng loạt, Sửa kênh;
  để chạy ≥ 5 phút xem tỉ lệ mất kết nối; `--demo-devices=5000` cuộn lưới.
- Không kiểm được: DPI 150 % (không đổi cấu hình hiển thị của máy — chủ dự án xem), mở form trong designer Visual Studio.
- Kiểm `git diff` chỉ chạm tệp ở mục "Được sửa".

## Kết quả (2026-11-21, Claude)

**Quyết định áp dụng:** Q1 nút "Thêm ▾" → **"Khác ▾"** (EN giữ "More"); Q2 **không làm CSV**; Q3 thêm `IDeviceCatalog.ValidateCreate`.

**Đã làm:**
- **L1** `TabHeader.OnTextChanged` gọi `Invalidate()` (`Controls/UiControls.cs`).
- **L2** Hàng chip / bộ lọc thành `TableLayoutPanel` 2 cột: chip bên trái (xuống dòng được), địa điểm / loại / hiện đã xoá neo bên phải;
  `StatusChip.MinCountDigits` (= 3) giữ chỗ cho số đếm ⇒ chip không đổi độ rộng khi số đổi.
- **L3** `DevicesPage.ChannelChipText`: tên rỗng / trùng mã kênh ⇒ "DO4 · Mức 0".
- **L4** `DemoDeviceCatalog.SimulateTick`: chỉ thiết bị đang kết nối mới mất kết nối, tự có lại sau 3–10 nhịp (`_reconnectIn`); có lại
  (kể cả "chưa rõ" → kết nối) thì kênh có lại giá trị. Thiết bị mất kết nối sẵn từ đầu giữ nguyên.
- **L5** Thêm / sửa / nhân bản hỏi đăng nhập **khi mở** hộp (`OpenEditor(operationKey, …)`), trước khi lưu vẫn kiểm lại phiên.
- **L6** `IDeviceCatalog.ValidateCreate` (chỉ đọc) — Demo dùng chung hàm `ValidateBatch` với `CreateManyAsync`; Legacy trả `ReadOnlySource` mọi dòng.
  Bộ dựng form gọn dùng chung `FormGrid` (`UiControls.cs`); `DeviceDialogBase(compact: true)`. Hộp Thêm hàng loạt: 3 nhóm, thêm Port / Unit / Chu kỳ đọc,
  cột **Kiểm tra** (Thêm mới / Lỗi + lý do) tự cập nhật sau 250 ms khi gõ, nút "Tạo n thiết bị", còn lỗi thì tắt; không đặt Enter = Tạo;
  kiểm trước bị lỗi ⇒ ghi log + báo trong hộp, coi là "chưa rõ" (không chặn, lúc tạo kiểm lại). Sửa hàng loạt, Sửa kênh: bố cục gọn, ô tích làm nhãn,
  tự co chiều cao theo nội dung.
- **L7** Tab Kênh: sắp xếp theo mọi cột (bấm lại đảo chiều; sắp theo mức tín hiệu / đổi lúc thì sắp lại khi dữ liệu sống đổi), lọc địa điểm,
  menu chuột phải (Sửa kênh, Đến thiết bị — bỏ bộ lọc đang che thiết bị đó), "Xem kênh" tìm theo **mã** và gõ đúng mã thì khớp chính xác,
  tiêu đề cột không xuống dòng, mẫu số "Đang hiện x / y kênh" không tính kênh của thiết bị đã xoá.
- **L8** `UiPreferences.Devices` (`DevicesPagePreferences`: hiện / ẩn **từng cột** dạng tên → bool, cột + chiều sắp xếp, ẩn khung kênh) lưu vào `server-ui.json`;
  cột chưa có trong tệp (thêm ở bản sau) lấy mặc định; `Save` với `Devices = null`
  giữ phần đang lưu (cửa sổ chính chỉ ghi ngôn ngữ — không phải sửa `MainForm`); không ghi trường null; giá trị lạ bỏ qua.
- **Thêm (thấy khi chạy):** nút chính bị tắt vẫn giữ nền xanh, trông như bấm được (cả nút "Áp dụng" của xem trước nhập Excel) ⇒ `DeviceDialogBase.ApplyOkStyle`:
  tắt thì tô kiểu nút phụ. Chữ mới VI + EN: `Bulk_CreateCount`, `Bulk_Summary`, `Bulk_Errors`, `Bulk_Hint`, `Bulk_ColStatus`, `Bulk_ValidateUnavailable`,
  `Dev_GoToDevice`; bỏ `Bulk_Create`, `Bulk_Count`; `Dev_More` VI = "Khác".

**Kiểm:**
- `dotnet build CmsAlarmNext.sln` 0 cảnh báo / 0 lỗi; `dotnet test`: Infrastructure 13/13, Server.Ui **119/119** (thêm 16 test trong
  `DevicesPageCompletionTests.cs`: L1 vẽ lại tab, L2 độ rộng chip, L3 chữ chip kênh, L4 2 000 nhịp giả lập < 20 % mất kết nối + kênh có giá trị,
  L6 `ValidateCreate` = lỗi của `CreateManyAsync` và không ghi, nguồn chỉ đọc, xem trước báo 3 dòng trùng IP và tắt nút, kiểm trước lỗi vẫn cho tạo,
  L7 "Xem kênh" đúng thiết bị (mã T-1 không lẫn T-10) + mẫu số, sắp xếp / đảo chiều, L8 mở lại trang giữ lựa chọn + lưu chỉ ngôn ngữ không xoá lựa chọn,
  giá trị lạ ⇒ mặc định, tệp sở thích cũ vẫn đọc được).
- Build / test bằng `--artifacts-path` ra thư mục tạm: `bin\Debug` và `bin\Release` của repo đang bị hai bản Server của chủ dự án + Visual Studio khoá.
- Chạy bản mẫu (dữ liệu mẫu, không mở kết nối) và xem bằng mắt: tab Thiết bị / Kênh ở VI và EN (tab "Devices" đúng chữ, bộ lọc không nhảy, "DO4 · Level 0",
  sắp theo Tên kênh, menu chuột phải → Đến thiết bị chọn đúng dòng, "Khác ▾"), bấm "+ Thêm thiết bị" khi chưa đăng nhập ⇒ hỏi đăng nhập trước khi mở form,
  Thêm hàng loạt với dải 192.168.10.9–.12 ⇒ 3 dòng lỗi đỏ. Hộp Sửa hàng loạt / Sửa kênh / xoá / xem trước nhập chụp bằng cách dựng ẩn rồi vẽ ra ảnh
  (thấy và sửa lỗi hộp bị bẹp còn 81 px — xem bài học 2).
- Không còn dòng LF trong các tệp đã sửa (CRLF); `git diff` chỉ chạm tệp ở mục "Được sửa" (+ test mới).

**Chưa kiểm / lưu ý:**
- Hộp Sửa hàng loạt / Sửa kênh chưa mở bằng `ShowDialog` thật trên màn hình (chỉ dựng ẩn + vẽ ảnh; ô chọn trong ảnh hiện trắng là do cách vẽ ẩn).
- DPI 150 %, mở form trong designer Visual Studio — chưa kiểm. Tỉ lệ mất kết nối khi để chạy lâu chỉ kiểm bằng test 2 000 nhịp (~50 phút giả lập), chưa để app chạy lâu.
- L5 không có test tự động (hộp đăng nhập là hộp thoại modal) — đã kiểm bằng tay.
- `DeviceEditorPanel` vẫn tự dựng lưới form riêng (chưa chuyển sang `FormGrid`) — giữ nguyên để không đụng form chủ dự án đã duyệt.
- Hai bản Server chủ dự án đang mở chạy code cũ — cần build lại / mở lại để thấy thay đổi.
- Khi chạy thử, Claude bấm đổi ngôn ngữ nên `%LocalAppData%\CMSAlarmNext\server-ui.json` từng bị ghi `en` (21:40) — đã đổi lại `vi`.

**Bài học (chủ dự án quyết định có chép vào CLAUDE.md không):**

| # | Triệu chứng | Nguyên nhân | Cách xử lý | Phạm vi |
|---|---|---|---|---|
| 1 | Đổi EN mà tab "Thiết bị" vẫn tiếng Việt; test "không còn khoá thô" vẫn xanh | Control tự vẽ chỉ vẽ lại khi đổi kích thước; chữ mới cùng độ rộng ⇒ không vẽ | `OnTextChanged` gọi `Invalidate()` | Mọi control `UserPaint` có chữ |
| 2 | Hộp thoại co theo nội dung bị bẹp còn 81 px | Trong `OnLoad` form chưa hiện ⇒ `Control.Visible` của mọi control con = false | Không lọc theo `Visible` khi đo trong `OnLoad` | Mọi form tự co chiều cao |
| 3 | Nút chính bị tắt trông như vẫn bấm được | Nút `FlatStyle.Flat` giữ nguyên nền màu nhấn khi tắt | Đổi kiểu khi `EnabledChanged` | Nút chính nền tối |
| 4 | `dotnet build` lỗi MSB3021/MSB3027 không chép được tệp | Bản Server đang chạy (và Visual Studio) khoá `bin\Debug` / `bin\Release` | `--artifacts-path <thư mục tạm>`; không dừng tiến trình của chủ dự án | Mọi phiên khi chủ dự án đang chạy app |

**Bổ sung 2026-11-21 (chủ dự án yêu cầu "sửa mọi địa điểm, mọi loại thành Tất cả, thêm 2 cột Số DI, Số DO sau cột loại"):**
- Ô lọc địa điểm / loại (tab Thiết bị) và ô lọc địa điểm (tab Kênh): "Tất cả" (EN "All") — khoá `Dev_AllSites`, `Dev_AllProfiles`.
- Cột **Số DI**, **Số DO** (EN "# DI", "# DO") ngay sau cột Loại, hiện mặc định, sắp xếp được, có trong Chọn cột; **đếm theo kênh thật** của thiết bị
  (không theo hồ sơ — dữ liệu CMS cũ có thể ít kênh hơn 6 + 6); canh giữa. Tiêu đề lưới thiết bị không xuống dòng.
- Lưu chọn cột đổi từ "danh sách cột hiện" sang "tên cột → hiện / ẩn" để tệp sở thích cũ không làm ẩn hai cột mới.
- (Chỉnh L2 khi làm GD-02c) có chip "Chưa rõ" thì hàng chip từng xuống dòng ở cửa sổ 1280 px ⇒ ô lọc 130 / 100 px, chip ít số giữ chỗ 2 chữ số,
  "Hiện thiết bị đã xoá" → "Hiện đã xoá" — chi tiết ở phiếu GD-02c.
- Kiểm: build 0 cảnh báo / 0 lỗi; test Server.Ui **121/121** (thêm: thứ tự cột + số đếm theo kênh thật với thiết bị 2 DI + 1 DO, chữ "Tất cả",
  tệp sở thích không nhắc cột mới ⇒ cột mới vẫn hiện); chụp trang dựng ẩn ở VI / EN 1 040 px: tiêu đề một dòng, không bị cắt.

**Commit:** `c53d55f` trên nhánh `main` (gộp chung với GD-02c — hai phiếu sửa cùng tệp), 2026-11-21, theo yêu cầu chủ dự án. Chưa push.
