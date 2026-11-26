# Bố cục MainForm — 2026-11-25

Trạng thái: Đã sửa M1 — chờ kiểm tra lại; M2 chờ chủ dự án quyết (Claude sửa theo duyệt 2026-11-26)
Người triển khai: Codex
Người kiểm tra: Claude

## Đọc trước
AGENTS.md, CLAUDE.md, docs/tasks/README.md.

## Bối cảnh
Chủ dự án duyệt hướng phác thảo trong chat và giao Codex chỉnh giao diện. Bản phác thảo: `docs/reviews/mainform-sketch/mainform-layout.html`.

## Yêu cầu / tiêu chí nghiệm thu
1. Đưa báo động, sự cố, vùng bỏ qua lên đầu, bộ đếm chính lớn và dễ đọc.
2. Dịch vụ / thiết bị ở giữa, tài nguyên / CSDL bên dưới; thông tin máy chủ thu gọn mặc định, mở lại được.
3. Giữ nguồn số liệu và phân quyền. Theo duyệt bổ sung: bỏ ARM/DISARM trên thanh trên, đưa trạng thái ARM xuống hàng riêng dưới ba thẻ; nút Quản lý khu vực dẫn đến Bản đồ, giám sát. Không thêm trạng thái thiết bị suy diễn từ số dư.
4. Đọc được VI/EN ở 1280×800 và 1024×680; nội dung dài cuộn được.
5. Nhãn dữ liệu mẫu bớt lấn át cảnh báo, nguồn dữ liệu chi tiết còn trong tooltip; nhãn sự cố nói rõ chưa xác nhận.

## Được sửa
- src/Server/CmsAlarmNext.Server.Ui/Controls/InfoCard.cs
- src/Server/CmsAlarmNext.Server.Ui/Pages/OverviewPage.cs
- src/Server/CmsAlarmNext.Server.Ui/Shell/MainForm.cs
- src/Server/CmsAlarmNext.Server.Ui/Shell/MainForm.Designer.cs
- src/Server/CmsAlarmNext.Server.Ui/Resources/Strings.resx
- src/Server/CmsAlarmNext.Server.Ui/Resources/Strings.en-US.resx
- tests/CmsAlarmNext.Server.Ui.Tests/OverviewLayoutTests.cs
- docs/tasks/2026-11-25-mainform-layout.md

## Không được
Đổi nghiệp vụ, nguồn dữ liệu, phân quyền, điều khiển thiết bị / DB thật, commit hoặc push.

## Bẫy liên quan
- Đã bỏ hai nút ARM/DISARM mẫu khỏi khung cửa sổ theo duyệt bổ sung. Trang Bản đồ, giám sát vẫn là PlannedPage: chưa tạo tính năng quản lý hoặc điều khiển khu vực thật.
- Tổng thiết bị không được tự trừ thành trạng thái Unknown khi chưa có hợp đồng dữ liệu.
- Cửa sổ nhỏ và nhãn VI/EN dài có thể làm các dòng vượt khỏi thẻ.
- Chỉ các chữ riêng giao diện Server thay đổi; ba khóa Overview_AreaStatus / Overview_AreaSummary / Overview_ManageAreas chỉ phục vụ trang Server, đủ VI/EN.

## Tự kiểm
- `dotnet build tests/CmsAlarmNext.Server.Ui.Tests/CmsAlarmNext.Server.Ui.Tests.csproj --no-restore -m:1 -p:UseSharedCompilation=false`
- `dotnet test tests/CmsAlarmNext.Server.Ui.Tests/CmsAlarmNext.Server.Ui.Tests.csproj --no-build --no-restore --filter "FullyQualifiedName~OverviewLayoutTests|FullyQualifiedName~LocalizationTests|FullyQualifiedName~UiIconsTests"`
- Test bố cục chỉ dựng DemoEnvironment trong bộ nhớ, không chạy host / thiết bị / DB thật. Đặt biến môi trường `CMS_UI_PREVIEW_DIR` vào thư mục `.run/mainform-preview` nếu cần ảnh DrawToBitmap.
- `git diff --check`.

## Kết quả — người triển khai ghi
- Đã sửa đúng các tệp trên. Thứ tự thẻ theo mức cần chú ý; bộ đếm lớn; sáu dịch vụ mỗi dòng; máy chủ mở/thu gọn; nhãn dữ liệu mẫu chuyển nền trung tính và chi tiết nguồn đặt trong tooltip.
- Đã build Server và project test thành công, 0 warning / 0 error.
- 16 test bố cục, bản địa hóa, icon đạt sau thay đổi bổ sung; đã kiểm nút Quản lý khu vực chuyển đúng trang và không còn nút điều khiển ở thanh trên; VI/EN, 1280×800 và 1024×680. Đã sửa tràn nhãn ở thẻ cảnh báo và thẻ máy chủ do kiểm tra phát hiện.
- Đã xem ảnh render MainForm bằng dữ liệu mẫu. Ảnh nằm trong `.run/mainform-preview` (gitignore).
- Không có `build.ps1` trong checkout này nên không chạy được `-ChecksOnly`; kiểm khóa VI/EN bằng LocalizationTests.
- Testhost không kết nối được trong sandbox (timeout 90 giây); chạy lại cùng bộ test ngoài sandbox thành công. Build dùng một worker, tắt compiler server để tránh lỗi kết nối named pipe trong môi trường chạy.
- Chưa kiểm đa màn hình / DPI 125–200%, dữ liệu dài thực tế hoặc thiết bị thật. Chưa có review độc lập của Claude.

## Duyệt bổ sung trong chat — 2026-11-25
- Chủ dự án duyệt thiết kế lại cụm ARM/DISARM đang lạc lõng ở thanh trên.
- Đã thêm hàng Trạng thái khu vực ngay dưới ba thẻ cảnh báo, hiển thị số ARM theo snapshot và nút Quản lý khu vực. Không tạo lệnh điều khiển mới; điều hướng tới trang Bản đồ, giám sát hiện có.
- Build 0 warning / 0 error; 16/16 test đạt; đã xem lại ảnh VI 1280×800 và EN 1024×680.

## Kiểm tra — người kiểm tra ghi (Claude, 2026-11-25)
- Đúng phạm vi: diff chỉ chạm tệp được phép; nguồn số liệu, phân quyền không đổi. Cả bộ test 1 407 đạt. Quét 300 cỡ cửa sổ × VI / EN: không control nào tràn; đã xem ảnh VI 1280.

| Mã | Mức · khả năng | Kết luận (đã tái hiện) | Đề xuất |
|---|---|---|---|
| M1 | P2 · thường | Nhãn **"Dữ liệu mẫu" bị cắt thành "Dữ liệu m…"** dù còn chỗ (tiếng Việt, `--no-db`): tự tính rộng 97 px, nhãn cần 98 px (`MeasureText` thiếu 1 px so với `Label`). Nhãn này là thứ báo người trực đang xem dữ liệu giả | Sửa: rộng = `Math.Min(240, GetPreferredSize(Size.Empty).Width)` thay `MeasureText + Padding` |
| M2 | Cần chủ dự án quyết | Nút **"Quản lý khu vực"** dẫn tới Bản đồ, nhưng đợt bản đồ đã chốt **không** làm đa giác khu vực và ARM (`Ke-hoach-ban-do.md` mục 1, chốt 3) ⇒ sau MAP-04 bấm vào sẽ không có gì để quản lý | Đề xuất đổi chữ thành "Mở Bản đồ, giám sát", đổi lại khi làm G1-A5 |
| M3 | P3 | Còn thừa: khoá `Header_Arm`, `Header_Disarm`, `Header_ArmTip`, `Header_ArmSummary`, `Alarms_AreasArmed` (hai resx); màu `UiTheme.DemoBadge*`; hai chỗ dòng trống kép trong `MainForm.cs`; bốn khoá `Cam_*` viết một dòng khác kiểu tệp | Không bắt buộc |

- Không kiểm được: DPI 125–200 %, đa màn hình.
- **Kết luận: Cần sửa** M1; M2 chờ chủ dự án quyết.

## Mốc commit — Codex
- Commit giao diện: 3485ada trên nhánh main, theo yêu cầu chủ dự án.
- Tự kiểm ngay trước commit: build thành công (0 warning / 0 error), 74/74 test liên quan đạt.

## Sửa sau kiểm tra — Claude (chủ dự án chọn "Claude sửa", 2026-11-25)
- M1: bề rộng nhãn lấy từ chính nhãn (`GetPreferredSize`), tối đa 240 px; nhãn nguồn dài hơn thì cắt, đầy đủ ở tooltip. Đã nằm trong commit `3485ada`.
  Test VI / EN: "Dữ liệu mẫu" / "Sample data" hiện đủ; nhãn nguồn dài bị cắt ở 240 px. Đã xem ảnh: "Dữ liệu mẫu" đủ chữ.
- M2 (chữ nút "Quản lý khu vực") và M3: chưa làm — M2 chờ chủ dự án quyết.
