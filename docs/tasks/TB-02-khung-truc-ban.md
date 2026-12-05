# TB-02 — Khung màn hình trực ban với dữ liệu mẫu tĩnh (xem được bằng F5) — 2026-12-05

Trạng thái: Chờ kiểm tra (commit `08b9360` — chờ chủ dự án xem F5 + Codex review)
Loại: Tính năng (giao diện)
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`docs/Ke-hoach-client-truc-ban.md` mục 1.2, 2.2–2.3, 2.6; phiếu `TB-01-wpf-nen-fluent.md`.

## Bối cảnh
Chủ dự án muốn nhìn giao diện trực ban thật trước khi làm logic. Server chưa có API ⇒ dùng dữ liệu mẫu tĩnh trong `Client.Sdk.Fake`.
Store / luồng realtime / lệnh làm ở TB-03…TB-06; phiếu này chỉ dựng khung và VM hiển thị.

## Yêu cầu / tiêu chí nghiệm thu
1. `Client.Sdk/Contracts`: DTO tối thiểu (bản ghi bất biến, thời gian UTC): `SiteKey` (Local = `Guid.Empty`), `SiteDto`, `SiteStatusDto`
   (ARM, kết nối), `IncidentDto` (loại Báo động / Sự cố, ưu tiên 0–4, trạng thái Mới / Đã nhận, site, nguồn, thời điểm, người nhận), `EventDto`.
2. Project mới `Client.Sdk.Fake` (net10.0, chỉ tham chiếu Sdk): `SampleWorld` cố định theo một mốc giờ — ~12 site tên tiếng Việt có dấu
   (Local đầu, một site mất kết nối, một site nhiều báo động, một tên rất dài, một site không có thiết bị), vụ báo động + sự cố, ~30 sự kiện.
3. Presentation `Operator/`: `OperatorViewModel` (gộp các vùng, chọn vụ / site, tab giữa), `SiteListViewModel` (tìm **bỏ dấu**, lọc
   "chỉ site có báo động", Local luôn đầu rồi theo tên), `AlarmQueueViewModel` (hai tab Báo động / Sự cố, sắp ưu tiên giảm dần rồi thời gian cũ trước),
   `IncidentDetailViewModel`, `SiteDetailViewModel`, `EventLogViewModel` (mới nhất trên cùng). Không tham chiếu WPF; chữ qua `ILocalizer`.
4. Desktop: sau đăng nhập vào màn trực ban (thay `HomeView`): thanh tiêu đề (trạng thái Server, bộ đếm báo động mới, tắt tiếng, Tra cứu, VI/EN,
   người dùng, Đăng xuất); trái danh sách site (huy hiệu ARM, bộ đếm báo động / sự cố, chấm kết nối); giữa tab Bản đồ (khung chỗ "TB-09") / Vụ / Site;
   phải hàng đợi; dưới nhật ký thu gọn + kéo giãn (`GridSplitter`). Nút Nhận / Trả / Đóng, ARM / DISARM, Tra cứu, Tắt tiếng hiện nhưng **khoá**,
   tooltip "Sắp có". Màu trạng thái theo kế hoạch mục 1.1, luôn kèm chữ / icon.
5. Mọi chữ hiển thị VI + EN trong resx; đổi ngôn ngữ lúc chạy đổi cả chữ trong VM (trạng thái vụ, ARM…).
6. Test VM: tìm bỏ dấu ("cau giay" ra "Cầu Giấy"), lọc, bộ đếm, sắp xếp site và hàng đợi, chọn vụ ⇒ tab Vụ, đổi ngôn ngữ phát lại chữ.

## Được sửa — CHỈ các tệp này
- `src/Clients/CmsAlarmNext.Client.Sdk/**`, `src/Clients/CmsAlarmNext.Client.Sdk.Fake/**` (mới), `src/Clients/CmsAlarmNext.Desktop.Presentation/**`,
  `src/Clients/CmsAlarmNext.Desktop/**`, `tests/CmsAlarmNext.Desktop.Presentation.Tests/**`, `CmsAlarmNext.sln`
- `docs/tasks/TB-02-khung-truc-ban.md` — chỉ Kết quả và trạng thái; `tiendotrienkhai.md`.

## Không được
- Logic lệnh thật (Nhận / Đóng / ARM), store / luồng realtime (TB-03…), vẽ bản đồ (TB-09), âm thanh (TB-07).
- `Desktop.Presentation` / `Client.Sdk` tham chiếu `Client.Sdk.Fake` hoặc WPF. Thêm gói ngoài 3 gói của TB-01. Commit khi chưa được yêu cầu.

## Bẫy liên quan
- Binding ngày giờ theo `FrameworkElement.Language` ⇒ VM định dạng sẵn chuỗi thời gian.
- Tìm bỏ dấu: `CompareInfo.IndexOf(..., CompareOptions.IgnoreNonSpace | IgnoreCase)`; "đ" không tách dấu ⇒ quy đổi riêng `đ → d`.
- Gotcha 5–6 như TB-01.

## Tự kiểm
- Build 0 cảnh báo, test xanh (`--artifacts-path`).
- F5 (profile Dev): đăng nhập giả → đủ 4 vùng + thanh tiêu đề; tìm / lọc site; chọn vụ → tab Vụ; chọn site → tab Site; thu gọn nhật ký; VI ↔ EN; 150 % DPI nếu kiểm được.

## Kết quả — người triển khai ghi
- Commit: `08b9360` (mã TB-01 + TB-02, chung một commit vì cùng sửa `App.xaml.cs`, resx, sln); kế hoạch `d6523bf`.
- Tệp đã sửa: `Client.Sdk/Contracts/MonitorContracts.cs` (DTO + `DeviceStatusDto`, `MonitorSnapshot`, `EventCodes`), `Client.Sdk/IMonitorFeed.cs`
  (+ `UnsupportedMonitorFeed`, `ServerNotSupportedException`); project mới `Client.Sdk.Fake` (`SampleWorld` 12 site / 14 thiết bị / 20 vụ / 32 sự kiện,
  `SampleMonitorFeed` trễ 400 ms); `Desktop.Presentation/Operator/*` (6 tệp); `Desktop/Views/Operator/OperatorView`, `OperatorHeaderView`; test
  `OperatorViewModelTests.cs`, `SampleWorldTests.cs`.
- Đã kiểm / kết quả:
  - Build / test như TB-01 (92 test client đạt). Test VM: bỏ dấu ("cau giay" ra Văn phòng Cầu Giấy và site có địa chỉ ở Cầu Giấy), lọc "chỉ site có báo động",
    bộ đếm site, Local đầu rồi tên (vi-VN), hàng đợi ưu tiên ↓ rồi cũ trước, chọn vụ ⇒ tab Vụ + diễn biến đúng vụ, chọn site ⇒ tab Site, site không trạng thái
    ⇒ "Không rõ" (không phải DISARM), lỗi nạp (chưa hỗ trợ / lỗi khác / huỷ / nạp lại), đổi ngôn ngữ phát lại chữ, huỷ đăng ký localizer.
    `SampleWorld`: cùng mốc giờ ⇒ cùng dữ liệu, qua JSON không mất, tham chiếu nhất quán.
  - Chạy thật (ảnh cửa sổ app): đủ 4 vùng; chọn vụ ⇒ tab Vụ; chọn site không thiết bị ⇒ "Site chưa có thiết bị"; tìm "cau giay" ⇒ 2 / 12 site;
    tab Sự cố; EN đổi mọi chữ (kể cả trong VM); thu gọn nhật ký.
  - Khác phiếu: các nút thao tác của trang (bộ đếm, Tắt tiếng, Tra cứu, VI / EN, Đăng xuất) đặt ở hàng ngay dưới thanh tiêu đề (không đặt trong `TitleBar`
    để không vướng vùng kéo cửa sổ). Tìm bỏ dấu dùng chuẩn hoá FormD + bỏ dấu + `đ → d` (thay `CompareInfo`), cùng hành vi, có test.
- Chưa kiểm / lý do: 150 % DPI (TB-13). Điểm giao diện thấy khi chạy, để TB-13 / chủ dự án quyết: dòng đang chọn nền xanh nhấn mạnh làm chữ màu (×3, huy hiệu)
  khó đọc; cột Site của nhật ký cắt chữ không có "…"; "Sự kiện gần đây" của site không có sự kiện thì để trống.

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
