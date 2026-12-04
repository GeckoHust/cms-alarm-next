# GD-05k — Ô số theo mẫu VMS Pro (Bảng điều khiển + Tổng quan) — 2026-12-04

Trạng thái: Chờ kiểm tra — Claude làm xong 2026-12-04; commit `7c56117` (chủ dự án duyệt kế hoạch 2026-12-04)
Loại: Giao diện
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, phiếu GD-05c (ô số Tổng quan), GD-05d / GD-05j (Bảng điều khiển).

## Bối cảnh
Chủ dự án gửi ảnh "Tổng quan hệ thống" của web admin VMS Pro: ô số có nhãn nhỏ xám ở trên, số đậm có màu ngay dưới, lề trên / dưới gần bằng nhau, viền mảnh.
Ô số hiện tại (`StatTile`): nhãn giữ chỗ 2 dòng, số `Dock.Fill` + `BottomLeft` ⇒ số dồn sát đáy ô, khoảng trống lớn giữa nhãn và số; chỉ "chưa rõ" có màu.
Chủ dự án chốt: **chỉ sửa ô số** (không đổi đầu trang, không đổi màu nền); số đếm bằng 0 để **trắng** như mẫu. `StatTile` dùng chung ⇒ áp cho cả
Bảng điều khiển và Tổng quan hệ thống.

## Yêu cầu / tiêu chí nghiệm thu
1. Số nằm ngay dưới nhãn; đáy số cách đáy ô rõ ràng (≥ 8 px logic); các số trong một hàng thẳng hàng; nhãn xuống 2 dòng ở cửa sổ hẹp không bị cắt.
2. Màu số: mất kết nối, đang báo > 0 ⇒ đỏ tươi; chưa rõ, sự cố > 0 ⇒ vàng; bằng 0 / "—" ⇒ trắng; tỉ lệ kết nối đủ ⇒ xanh lá, thiếu ⇒ xanh lơ, không có đối tượng ⇒ trắng.
3. Ô có viền mảnh; màu trạng thái chung của các trang khác không đổi.
4. VI + EN, cửa sổ 1024 / 1280 px: chữ ô số không tràn (test cũ giữ đạt).

## Được sửa — CHỈ các tệp này
- `src/Server/CmsAlarmNext.Server.Ui/Controls/SiteCard.cs` (`StatTile`, `StatTileRow` mới, `CardPainter` thêm viền tuỳ chọn)
- `src/Server/CmsAlarmNext.Server.Ui/Theme/UiTheme.cs` (4 màu số liệu)
- `src/Server/CmsAlarmNext.Server.Ui/Pages/SiteDashboardPage.cs`, `Pages/OverviewPage.cs` (hàng ô số, gán số)
- Test: `tests/CmsAlarmNext.Server.Ui.Tests/StatTileTests.cs` (mới)
- Phiếu này.

## Không được
- Đổi đầu trang, lối tắt, danh sách, thẻ site, màu nền; thêm chữ resx; sửa Core / Infrastructure; thêm gói; commit khi chưa được yêu cầu; push.

## Bẫy liên quan
- Bin Debug / Release của Server có thể bị phiên đang chạy của chủ dự án khoá ⇒ build / test với `--artifacts-path` riêng.
- Tệp CRLF: không dùng `sed -i` của Git Bash.

## Tự kiểm
- `dotnet build CmsAlarmNext.sln`, `dotnet test CmsAlarmNext.sln` (0 cảnh báo, đạt hết); `.\build.ps1 -ChecksOnly`.
- Ảnh harness (`CMS_UI_PREVIEW_DIR`): Bảng điều khiển VI / EN, Tổng quan VI / EN 1024 / 1280.

## Kết quả — người triển khai ghi
- Tệp đã sửa:
  - `Controls/SiteCard.cs`: `StatTile` tự xếp (lề trái 14 / trên 12 / phải 10 / dưới 10 px logic, số cách nhãn 2 px), số `Segoe UI` Bold 16pt **tự thu nhỏ**
    14 / 12 / 10pt khi không vừa bề ngang (6 ô ở cửa sổ 1024 px: "111 / 116" cần 113 px, ô chỉ còn ~89 px — trước đây bị cắt "…"); `ShowCount` / `ShowRatio`;
    viền 1 px. `StatTileRow` mới: chia đều, khe 12 px, chiều cao nhãn = nhãn nhiều dòng nhất trong hàng, tự đặt chiều cao. `CardPainter.Fill` thêm `border` tuỳ chọn.
  - `Theme/UiTheme.cs`: `MetricOk` / `MetricInfo` / `MetricAlarm` / `MetricTrouble` (chỉ ô số dùng).
  - `Pages/SiteDashboardPage.cs`, `Pages/OverviewPage.cs`: hàng ô số dùng `StatTileRow`; gán số qua `ShowRatio` / `ShowCount`; bỏ `Ratio` / `SetCount` riêng.
  - Test mới `StatTileTests.cs` (12 ca): màu số đếm / tỉ lệ; bố cục 5 và 6 ô ở 740 / 770 / 1030 px VI + EN (số ngay dưới nhãn, cách đáy ≥ 8 px, thẳng hàng,
    nhãn và "116 / 116" không bị cắt); hàng rộng nhãn 1 dòng + số cỡ 16, hàng hẹp mọi ô cùng cao + số thu nhỏ.
  - Ngoài kế hoạch đã duyệt: tự thu nhỏ cỡ số (kế hoạch ghi "nếu cắt thì về Semibold" — Semibold vẫn không vừa số 3 chữ số ở 1024 px).
- Đã kiểm / kết quả:
  - `dotnet build CmsAlarmNext.sln` 0 cảnh báo (`--artifacts-path` riêng); test liên quan (`StatTileTests`, `OverviewLayoutTests`, `SiteDashboardTests`) 25 / 25 đạt;
    `dotnet test CmsAlarmNext.sln` đạt hết (MapView 78, Core 530, Infrastructure 277, DeviceGateway 63, Server.Ui 707).
  - Ảnh harness (`CMS_UI_PREVIEW_DIR`): Bảng điều khiển VI / EN 1280; Tổng quan VI / EN 1024 / 1280 — số ngay dưới nhãn, khoảng trống dưới số ≈ trên nhãn;
    "27 / 28" xanh lơ, "1" mất kết nối đỏ, sự cố "2" vàng, số 0 trắng.
- Chưa kiểm / lý do:
  - Cửa sổ thật ở DPI 125 / 150 % (harness vẽ ở 96 DPI).
  - `build.ps1 -ChecksOnly`: repo hiện không có `build.ps1`; việc này không đổi resx / version.

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
