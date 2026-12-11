# V2-02 — Client V2 P2: Alarm Center (UI-07) + Alarm Popup (UI-08), chạy Mock — 2026-12-11
Trạng thái: **Xong mã, chưa commit — chờ chủ dự án kiểm UI, sau đó Codex review** — chủ dự án duyệt phạm vi + Q1–Q6 theo đề xuất 2026-12-11 (Q6: P4 bật ngay, P2–P3 bật theo hàng đợi, P0–P1 chỉ vào danh sách).
Người triển khai: Claude (mặc định). Người review: Codex. Chủ dự án duyệt UI.
Căn cứ: `ClientV2_Design/UI_UX_MASTER_DESIGN.md` (UI-07, UI-08), `ClientV2_Design/IMPLEMENTATION_ROADMAP.md` (P2),
`ClientV2_Design/CLIENT_ARCHITECTURE.md` (mục 4 hợp đồng dịch vụ, mục 7 Mock), `docs/client-v2/API_GAP_ANALYSIS.md`.
Tiền đề: client WPF cũ đã gỡ (CLN-01); V2-01 (P1 + Camera) vẫn chờ chủ dự án kiểm UI — phiếu này có thể làm song song vì không sửa màn P1 ngoài điểm nối menu.

## 1. Vì sao làm UI-07 / UI-08 trước UI-05 / UI-06
Lộ trình ghi P2 "ưu tiên alarm lifecycle, queue / popup / dismiss / mute, không cướp focus". Đây là luồng cốt lõi của trực ban;
UI-05 (Monitoring Center) và UI-06 (Chi tiết trạm) chỉ đọc dữ liệu và mở UI-07 ⇒ làm ở phiếu V2-03 sau khi luồng vụ đã ổn.

## 2. Phạm vi
**Alarm Center (UI-07)** — một module trong workspace, mở từ launcher / sidebar / KPI Dashboard:
- Hàng KPI: số vụ theo Priority và theo trạng thái New / Acknowledged / Closed trong khoảng thời gian ghi rõ.
- Thanh lọc: phạm vi trạm (theo quyền), priority, loại (Alarm / Fault), trạng thái, khoảng thời gian, tìm kiếm, đặt lại.
- Lưới vụ: thời gian, priority, loại, trạm, nguồn, trạng thái, người nhận, thời gian chờ. Sắp: priority giảm dần (P4 trước) → chờ lâu trước → Id.
  Vụ mới tới **không đổi dòng đang chọn và không cướp focus**; có chỉ báo "N vụ mới".
- Panel chi tiết: thông tin vụ, timeline (tạo / nhận / ghi chú / đóng), khối xác minh camera / bản đồ ghi rõ "chưa tích hợp" (không hiển thị hình giả như thật).
- Hộp xử lý: Nhận, Ghi chú, Đóng (kèm mã kết quả — Q2). "Trả vụ / chuyển tiếp" hiển thị Unsupported (hợp đồng Server chưa có).
**Alarm Popup (UI-08)** — một Popup Manager cho mỗi phiên:
- Hàng đợi ưu tiên; mỗi lúc **một** popup + số vụ còn chờ; burst 100 vụ không tạo 100 cửa sổ.
- Nội dung: loại / priority, trạm, nguồn, thời gian; nút Nhận / Mở Alarm Center / Tắt tiếng / Đóng popup.
- Không chiếm focus nhập liệu (`ShowActivated = false`); Đóng popup chỉ ẩn hiển thị, Tắt tiếng chỉ đổi chỉ báo — **không đổi State vụ**.
- Đăng xuất / hết phiên đóng mọi popup. Âm thanh: chỉ có chỉ báo trên giao diện, **không phát âm thanh thật** trong phiếu này (Q1).

**Mock:** mở rộng `MockBackend` thành một MockWorld vụ dùng chung (seed cố định, đồng hồ điều khiển được):
sinh vụ mới theo kịch bản (bình thường / burst / xung đột version), lệnh Nhận / Đóng trả `Succeeded | Rejected | Unknown` có correlation id;
Unknown ⇒ client đọc lại trạng thái, không retry vô hạn. Xung đột version ⇒ hiện trạng thái mới để người trực đối soát.
Lệnh Mock ghi audit giả có nhãn DEMO. Không HTTP / SignalR / DB / thiết bị.

**Ngoài phạm vi:** UI-05, UI-06, UI-09 (bản đồ), video thật, âm thanh thật, kết nối Server thật (P5), cấu hình popup / âm thanh (UI-18).

## 3. Tệp dự kiến
- Presentation: `Contracts/AlarmContracts.cs` (IAlarmService, CommandResult), `Models/AlarmModels.cs`, `Modules/Alarms/AlarmCenterViewModel.cs`,
  `Modules/Alarms/AlarmPopupManager.cs`, `Modules/Alarms/IncidentSorter.cs` (logic thuần, test riêng); sửa nhỏ `Modules/Home/ClientViewModel.cs` (đăng ký module).
- Services: `Mock/MockAlarmWorld.cs`, `Mock/MockAlarmService.cs`; sửa `Mock/MockBackend.cs` nếu cần dùng chung dataset với Dashboard.
- WPF: `Modules/Alarms/AlarmCenterView.xaml(.cs)`, `Modules/Alarms/AlarmPopupWindow.xaml(.cs)`, `Services/UiServices.cs` (cửa sổ popup qua service),
  `App.xaml.cs` (DI), `Shell/MainWindow.xaml` (menu), `Resources/Strings.resx`, `Strings.en-US.resx`.
- Test: `tests/CMSAlarmNext.Client.Presentation.Tests/AlarmCenterTests.cs`, `AlarmPopupTests.cs`; `Services.Tests/MockAlarmWorldTests.cs`; ảnh trong `Ui.Tests/PreviewTests.cs`.
- Tài liệu: `docs/client-v2/IMPLEMENTATION_STATUS.md`, `TEST_REPORT.md`, ảnh `docs/ui-preview/client-v2/p2/`, `tiendotrienkhai.md`.
- **Không sửa:** Server, Core, Infrastructure, DB, `Client.Sdk`, `Directory.Packages.props`, `lib/vxplayer`, `spikes/`.

## 4. Câu hỏi cho chủ dự án (đề xuất in đậm)
1. **Âm thanh**: kêu tới khi có người Nhận; Tắt tiếng tới vụ mới kế tiếp. Phiếu này chỉ làm chỉ báo, âm thanh thật để phiếu sau — **đồng ý?**
2. **Mã kết quả đóng vụ** (danh sách cố định): Báo động thật · Báo nhầm – thiết bị · Báo nhầm – người dùng · Thử nghiệm · Đã liên hệ khách · Khác (bắt buộc ghi chú).
3. **Đóng vụ bắt buộc Nhận trước**; ghi chú tuỳ chọn trừ mã "Khác".
4. Nhận vụ đã có người khác nhận: **từ chối, hiện người đang giữ** (chưa làm "tiếp quản").
5. Sự cố (Fault): **cùng vòng đời và cùng popup** với báo động, khác màu / nhãn.
6. Popup: **góc dưới phải màn hình chính, không cướp focus**; P4 hiện ngay, P0–P1 chỉ vào hàng đợi không bật popup?

## 5. Tự kiểm
- Build solution 0 cảnh báo (`--artifacts-path .run\client-v2-artifacts` — test V2 tìm repo theo thư mục bin, artifacts ngoài repo sẽ lỗi "Không tìm thấy repo").
- Test logic: sắp xếp, lọc phạm vi fail-closed (quyền rỗng ⇒ không thấy vụ), vụ trùng / version cũ không tăng số, Unknown ⇒ đọc lại,
  xung đột version, popup một cửa sổ khi burst 100, đóng / tắt tiếng không đổi State, đăng xuất đóng popup, không cướp chọn dòng.
- Ảnh Dark / Light × VI / EN cho Alarm Center (bình thường, trống, lỗi, xung đột) và Popup (một vụ, hàng đợi N).
- Chưa kiểm được trong phiếu: DPI thực / hai màn hình, âm thanh thật, Server thật.

## 6. Kết quả
2026-12-11 · Claude · `main` · **chưa commit**.
- Presentation: `IAlarmService` / `IAlarmSimulator` (`Contracts/AlarmContracts.cs`), `Models/AlarmModels.cs`; `Modules/Alarms/IncidentSorter.cs` (sắp xếp, lọc fail-closed,
  đọc ngữ cảnh drill `scope= / period= / filter= / incident=`, điều kiện popup), `AlarmCenterViewModel.cs`, `AlarmPopupManager.cs`; `ClientViewModel` tạo Alarm Center thật cho
  module "Alarms", drill từ Dashboard / popup dùng lại **một** tab Báo động; popup tạo khi đăng nhập, huỷ khi đăng xuất.
- Mock: `MockAlarmWorld` (trạng thái vụ dùng chung với Dashboard qua `MockBackend.World`; luật Nhận / Ghi chú / Đóng, version, người giữ, Unknown, sinh vụ), `MockAlarmService` (trễ 80 ms, kịch bản Empty / Error).
- WPF: `AlarmCenterView`, `AlarmPopupView`, `AlarmPopupWindow` (`ShowActivated=false`, Topmost, góc dưới phải vùng làm việc), `AlarmPopupHost` trong `Services/UiServices.cs`
  (chỉ hiện khi cửa sổ chính đã Loaded; không đặt Owner để vẫn hiện khi cửa sổ chính thu nhỏ), `OffsetConverter`; DI trong `App.xaml.cs`; resx +72 khoá VI / EN.
- Q1–Q6 theo đề xuất: chỉ báo "● Đang báo", Tắt tiếng tới vụ mới kế tiếp; 6 mã đóng, "Khác" bắt buộc ghi chú; phải Nhận trước khi Đóng, chỉ người nhận đóng được;
  vụ người khác giữ ⇒ từ chối, hiện người giữ; Fault chung vòng đời / popup, nhãn khác màu; P4 chen lên, P2–P3 vào hàng đợi, P0–P1 chỉ vào danh sách.
- Tự kiểm: build `CmsAlarmNext.sln` 0 cảnh báo / 0 lỗi; Presentation 74/74 (+ `AlarmCenterTests` 15, `AlarmPopupTests` 8), Services 25/25 (+ `MockAlarmWorldTests` 6), UI harness 1/1.
  Ảnh `docs/ui-preview/client-v2/p2/`: 10 bình thường (+1366 VI), 11 người khác giữ vụ, 12 trống / dữ liệu cũ khi lỗi, 13 dồn dập 100 vụ ("N vụ mới"), 14 popup + hàng đợi — Dark / Light × VI / EN.
- Lỗi tìm được khi tự kiểm, đã sửa: trùng khoá resx có sẵn (`Search`, `Version`, `Mute` — đổi sang khoá riêng); dòng danh sách giãn quá vùng nhìn ở 1366
  (VirtualizingStackPanel đo dòng ngoài vùng nhìn không giới hạn bề rộng ⇒ chặn `MaxWidth` theo `ViewportWidth`); kết quả lệnh cũ còn hiện khi vụ rời danh sách.
- Chưa làm / chưa kiểm: ảnh popup một vụ riêng (đã có ảnh popup + hàng đợi); cửa sổ popup thật trên màn hình (harness không Show cửa sổ), không cướp focus khi đang gõ,
  DPI thực / hai màn hình, âm thanh thật (Q1 — phiếu sau), Server thật, "Trả vụ / chuyển tiếp" (Unsupported).
