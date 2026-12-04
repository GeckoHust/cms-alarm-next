# GD-05c — Trang Tổng quan hệ thống: thẻ từng site — 2026-11-27

Trạng thái: Chờ kiểm tra — Claude làm xong 2026-11-27; commit `922636d`, ARM trên thẻ `c8bced4` (2026-12-04) (chủ dự án duyệt `docs/Ke-hoach-quan-ly-site.md` 2026-11-27; chủ dự án gửi ảnh web admin VMS Pro làm mẫu cùng ngày)
Loại: Giao diện
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-quan-ly-site.md` mục 2.4, 2.5; phiếu GD-05a.

## Bối cảnh
Chủ dự án muốn trang Tổng quan hiển thị thông tin tổng thể các site như trang "Tổng quan hệ thống" của web admin VMS Pro: hàng ô số tổng, lưới thẻ
từng máy chủ (ở đây: từng site) có nút "Mở bảng điều khiển".

## Yêu cầu / tiêu chí nghiệm thu
1. Đầu trang: tiêu đề "Tổng quan hệ thống" + dòng mô tả; hàng ô số: Site, Thiết bị kết nối (x / y), Mất kết nối, Camera kết nối (x / y), Đang báo động,
   Sự cố chưa xác nhận.
2. Lưới thẻ site (tự chia cột theo độ rộng, xếp theo tên) + thẻ "(Chưa có site)" khi có thiết bị / camera chưa gắn site. Mỗi thẻ: chấm trạng thái
   (đỏ: đang báo; cam: có mất kết nối / chưa rõ; xanh: tốt; xám: chưa có thiết bị), tên, mô tả, thanh mức thiết bị kết nối và camera kết nối,
   số thiết bị / mất kết nối / chưa rõ, camera / camera mất, bản đồ, luật, đang báo; nút **Mở bảng điều khiển →** đặt site đang làm việc rồi mở
   trang của site (tạm: trang Thiết bị cho tới khi có Bảng điều khiển site ở GD-05d).
3. Danh mục chưa nạp ⇒ ghi "—" / "Đang nạp…", không bao giờ hiện 0 như "không có". "Đang báo" = báo động đang giữ của bảng nháy bản đồ
   (chưa phải vụ báo động có vòng đời — G1-A4), ghi rõ ở chú thích.
4. Phần máy chủ (dịch vụ, tài nguyên, CSDL, thông tin máy thu gọn) giữ ở cuối trang dưới tiêu đề "Máy chủ CMS". Bỏ ba thẻ Báo động / Sự cố / Bỏ qua và
   dải "Tình trạng khu vực" (khu vực đã bỏ ở GD-02f; báo động, sự cố lên hàng ô số), bỏ thẻ Thiết bị tổng (lên hàng ô số).
5. Chỉ tính lại khi số phiên bản dữ liệu đổi; cập nhật giá trị tại chỗ, chỉ dựng lại thẻ khi danh sách site đổi.
6. VI + EN đủ khoá. ARM theo site chưa hiện (chờ GD-05b).

## Được sửa — CHỈ các tệp này
- Mới: `Server.Ui/Sites/SiteOverview.cs` (tính số liệu thuần), `Server.Ui/Controls/SiteCard.cs` (thẻ site, ô số, khung xếp thẻ)
- Sửa: `Server.Ui/Pages/OverviewPage.cs`, `Resources/Strings*.resx`
- Test: `tests/CmsAlarmNext.Server.Ui.Tests/SiteOverviewTests.cs` (mới), `OverviewLayoutTests.cs`, `LocalizationTests.cs` (nếu cần)
- `docs/Ke-hoach-quan-ly-site.md` (trạng thái); phiếu này.

## Không được
- Sửa `Data/*`, `Shell/*` (GD-05b đang sửa `UiServices`); lọc các trang theo site (GD-05e); thêm gói; commit khi chưa yêu cầu; push.

## Bẫy liên quan
- MaterialSkinManager tô lại nền control; thẻ tự vẽ nền.
- `DrawToBitmap` có giới hạn (ô chọn hiện trắng) — chủ dự án xem bằng mắt.
- Tệp `.cs`/`.md` CRLF; `.resx` CRLF + BOM; `sed -i` của Git Bash làm mất CR.

## Tự kiểm
- `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test CmsAlarmNext.sln`.
- Test: đếm theo site (thiết bị đã xoá không tính, camera tắt, trạng thái thiếu = chưa rõ), báo động / luật quy về site qua thiết bị, danh mục chưa nạp ⇒ null,
  thẻ "(Chưa có site)", màu trạng thái; bấm "Mở bảng điều khiển" đặt site + đổi trang.
- Ảnh harness VI + EN, 1280 và 1024 px.

## Kết quả — người triển khai ghi
- Tệp đã sửa:
  - Mới: `Sites/SiteOverview.cs` (`SiteOverviewBuilder.Build`: đếm thiết bị / camera theo site bỏ đối tượng đã xoá, camera tắt = Tắt, chưa có trạng thái =
    Chưa rõ; luật và báo động quy về site qua thiết bị của đầu vào kể cả thiết bị đã xoá mềm; bản đồ theo `SiteId`; danh mục chưa nạp ⇒ null; thẻ
    "(Chưa có site)" khi có thiết bị / camera chưa gắn site; `SiteHealth`), `Controls/SiteCard.cs` (`StatTile`, `RatioBar`, `SiteCard`, `SiteCardPanel` —
    lưới tự chia 1–3 cột, tối thiểu ~300 px / thẻ).
  - Sửa: `Pages/OverviewPage.cs` (đầu trang + 6 ô số + lưới thẻ site; phần "Máy chủ CMS": Dịch vụ, CSDL, Tài nguyên, Thông tin máy thu gọn; bỏ thẻ
    Báo động / Sự cố / Bỏ qua / Thiết bị và dải khu vực; chỉ tính lại khi số phiên bản đổi, cùng danh sách site thì cập nhật tại chỗ;
    `SiteHomePage` = trang Thiết bị tạm thời), resx VI / EN (24 khoá mới; nhãn EN "Troubles (unacked)" cho vừa ô ở 1024 px).
  - Test: `SiteOverviewTests.cs` (mới, 7 test), `OverviewLayoutTests.cs` (bố cục mới: chữ ô số / thẻ không cắt, thẻ không chồng nhau, số mất kết nối đỏ,
    nút "Mở bảng điều khiển" đặt site và ô chọn site trên dải trạng thái theo).
- Đã kiểm / kết quả:
  - `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test CmsAlarmNext.sln` đạt hết (Server.Ui 659). Build / test dùng `--artifacts-path` riêng vì chủ dự án
    đang chạy Server (khoá `bin`).
  - Ảnh harness VI + EN, 1280 px (3 cột thẻ) và 1024 px (2 cột), mở rộng phần thông tin máy.
- Chưa kiểm / lý do:
  - ARM theo site chưa hiện trên thẻ — chờ GD-05b (phiên riêng) rồi gắn.
  - "Mở bảng điều khiển" tạm mở trang Thiết bị, và các trang chưa lọc theo site đang chọn (GD-05e); Bảng điều khiển site làm ở GD-05d.
  - Khoá resx cũ của các thẻ đã bỏ (Card_Alarms, Overview_AreaStatus…) chưa xoá — để dọn cùng lúc khi chắc không trang nào dùng.
  - Chưa xem trên cửa sổ thật (chủ dự án F5).

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
