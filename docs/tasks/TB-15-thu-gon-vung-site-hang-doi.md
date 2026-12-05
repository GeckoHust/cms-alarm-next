# TB-15 — Thu gọn / mở rộng vùng Site và vùng Hàng đợi — 2026-12-05

Trạng thái: Chờ kiểm tra (commit `f6b4545` — chờ chủ dự án xem F5 + Codex review). Chủ dự án duyệt 2026-12-05 theo đề xuất:
Q1 dải hẹp có bộ đếm, Q2 không nhớ trạng thái, Q3 không tự mở.
Loại: Tính năng (giao diện)
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`docs/Ke-hoach-client-truc-ban.md` mục 1.2; phiếu `TB-02-khung-truc-ban.md` (bố cục màn trực ban), `TB-14-cai-dat-mau-nen.md`.

## Bối cảnh
Chủ dự án yêu cầu 2026-12-05 (ảnh màn trực ban, khoanh vùng trái và phải): hai vùng **Site** (trái) và **Hàng đợi Báo động / Sự cố** (phải)
cho phép **hiển thị hoặc thu nhỏ**, để vùng giữa (Bản đồ / Vụ / Site) rộng hơn.

Hiện trạng: `OperatorView.xaml` lưới 5 cột — Site 300 px (min 220) | splitter | giữa `*` (min 420) | splitter | Hàng đợi 400 px (min 300).
Nhật ký dưới đã có thu gọn: `EventLogViewModel.IsExpanded` + code-behind co hàng về phần đầu, nhớ chiều cao đã kéo — làm tương tự cho hai cột.

## Phương án (đề xuất)
Thu gọn thành **dải hẹp ~44 px** (kiểu cửa sổ công cụ Visual Studio), **không ẩn hẳn** — màn báo động không được giấu mất thông tin báo động:
```
 Mở rộng:                                         Thu gọn:
┌ Site ……… 12/12  « ┐ … giữa … ┌ » Báo động | Sự cố ┐   ┌»┐ … giữa (rộng ra) … ┌«┐
│ 🔍 tìm             │         │ hàng đợi            │   │🏢│                    │🔔│
│ danh sách site     │         │                     │   │ 5│ (site có báo động) │17│ (báo động, đỏ)
│                    │         │                     │   │ 2│ (site có sự cố)    │ 3│ (sự cố, cam)
│                    │         │                     │   │S │ chữ dọc "Site"     │H │ chữ dọc "Hàng đợi"
```
- Nút « / » ở đầu mỗi vùng (tooltip "Thu gọn"); khi thu gọn, **bấm vào bất kỳ đâu trên dải** để mở lại (tooltip "Mở rộng").
- Dải Site: icon, số **site có báo động** (đỏ), số **site có sự cố** (cam), chữ dọc "Site". Dải Hàng đợi: icon chuông, số **báo động** (đỏ), số **sự cố** (cam),
  chữ dọc "Hàng đợi". Số 0 thì ẩn huy hiệu. Màu luôn kèm số (không chỉ dựa vào màu).
- Thu gọn: ẩn splitter của cột đó, vùng giữa chiếm chỗ. Mở lại: về đúng bề rộng đã kéo trước khi thu gọn.
- Trạng thái nằm ở ViewModel (`Sites.IsExpanded`, `Queue.IsExpanded`, mặc định mở) như `Log.IsExpanded`.

## Câu hỏi cho chủ dự án (phiếu ghi theo đề xuất)
- **Q1.** Thu gọn thành **dải hẹp có bộ đếm** (đề xuất) hay **ẩn hẳn** (chỉ còn nút trên thanh đầu)?
- **Q2.** Nhớ trạng thái thu gọn sau khi đăng xuất / mở lại app? Đề xuất **không** — mỗi lần đăng nhập đủ các vùng, tránh ca sau không thấy hàng đợi
  (nhật ký hiện cũng không nhớ).
- **Q3.** Hàng đợi đang thu gọn mà có báo động mới: **không tự mở** (đề xuất — không xô bố cục khi trực ban đang xem bản đồ); dải hiện số đỏ,
  bộ đếm "N báo động mới" trên thanh đầu vẫn có. Khi có luồng realtime (TB-05 / TB-07) dải nhấp nháy theo chính sách âm thanh / nhấp nháy chung.

## Yêu cầu / tiêu chí nghiệm thu
1. Đầu vùng Site có nút « ; đầu vùng Hàng đợi có nút » ; tooltip VI + EN.
2. Bấm ⇒ vùng co thành dải ~44 px với icon, huy hiệu số (đỏ / cam, ẩn khi 0), chữ dọc; splitter cột đó ẩn; vùng giữa rộng ra.
3. Bấm dải ⇒ mở lại đúng bề rộng trước khi thu gọn (kể cả bề rộng đã kéo bằng splitter).
4. Thu gọn cả hai vùng cùng lúc được; nhật ký dưới không bị ảnh hưởng; đổi ngôn ngữ / đổi bộ nền khi đang thu gọn vẫn đúng.
5. Bộ đếm trên dải cập nhật theo dữ liệu (lọc "chỉ site có báo động" không làm đổi số site có báo động).
6. Mỗi lần vào màn trực ban hai vùng đều mở (Q2).

## Được sửa — CHỈ các tệp này
- `src/Clients/CmsAlarmNext.Desktop.Presentation/Operator/SiteListViewModel.cs` (`IsExpanded`, `SitesWithAlarms`, `SitesWithFaults`)
- `src/Clients/CmsAlarmNext.Desktop.Presentation/Operator/AlarmQueueViewModel.cs` (`IsExpanded`)
- `src/Clients/CmsAlarmNext.Desktop/Views/Operator/OperatorView.xaml`, `OperatorView.xaml.cs`
- `src/Clients/CmsAlarmNext.Desktop/Resources/Strings.resx`, `Strings.en-US.resx` (`Pane_Collapse`, `Pane_Expand`, `Queue_Title`)
- `tests/CmsAlarmNext.Desktop.Presentation.Tests/OperatorViewModelTests.cs`
- `docs/Ke-hoach-client-truc-ban.md` (dòng TB-15), `tiendotrienkhai.md`, phiếu này.

## Không được
- Đổi cách thu gọn nhật ký dưới; đổi bố cục vùng giữa; thêm gói NuGet; lưu trạng thái vào `desktop.json` (Q2).
- Commit khi chủ dự án chưa yêu cầu; push.

## Bẫy liên quan
- Cột có bề rộng cố định (`300`, `400`) không tự co theo nội dung: khi thu gọn phải đổi `Width` sang `Auto` và `MinWidth` về 0, nhớ bề rộng cũ (như `LogRow`).
- Splitter `ResizeBehavior="PreviousAndNext"` kéo được cả khi cột kề đang thu gọn ⇒ phải ẩn splitter.
- Chữ dọc: `LayoutTransform` (không phải `RenderTransform`) để dải đo đúng chiều cao.
- Màu nền dải dùng `PaneBorder` (lớp trong suốt) để đi theo bộ nền TB-14.
- Gotcha 5 / 6: `--artifacts-path`, PrintWindow chỉ cửa sổ app, CRLF; `desktop.json` của chủ dự án sao lưu / trả lại khi chạy thử.

## Tự kiểm
- `dotnet build CmsAlarmNext.sln --artifacts-path <tạm>` 0 cảnh báo; `dotnet test` client + toàn sln xanh.
- Test VM: mặc định mở; đổi `IsExpanded`; `SitesWithAlarms` / `SitesWithFaults` đúng với dữ liệu mẫu và không đổi khi lọc / tìm.
- Chạy app chế độ giả: thu gọn từng vùng và cả hai, mở lại; chụp VI và EN, một bộ nền khác Navy; đăng xuất / đăng nhập lại ⇒ hai vùng mở.

## Kết quả — người triển khai ghi
- Tệp đã sửa: đúng danh sách "Được sửa".
  - `SiteListViewModel`: `IsExpanded` (mặc định true), `ToggleExpandedCommand`, `SitesWithAlarms` / `SitesWithFaults` (tính trên mọi site).
  - `AlarmQueueViewModel`: `IsExpanded`, `ToggleExpandedCommand` (bộ đếm dải dùng `AlarmCount` / `FaultCount` sẵn có).
  - `OperatorView.xaml`: kiểu `PaneCollapseButton`, `PaneRailButton`, `RailTitle`; cột / splitter có tên; mỗi vùng thêm dải thu gọn (nút cả dải, icon, huy hiệu đỏ / cam ẩn khi 0, chữ dọc).
  - `OperatorView.xaml.cs`: theo dõi `Sites` / `Queue` / `Log`; `ApplyColumnLayout` nhớ bề rộng, cột `Auto` khi thu gọn, ẩn splitter (nhật ký giữ nguyên cách cũ).
  - Resx VI + EN: `Pane_Collapse`, `Pane_Expand`, `Queue_Title`. Test: 2 test mới trong `OperatorViewModelTests` (client 115).
- Đã kiểm / kết quả (2026-12-05, `--artifacts-path %TEMP%\cmsnext-tb14`):
  - `dotnet build CmsAlarmNext.sln` 0 cảnh báo, 0 lỗi; `dotnet test CmsAlarmNext.sln`: client 115 (trước 113), MapView 78, Core 598, Infrastructure 285,
    DeviceGateway 63, Server.Ui 725 — đạt hết.
  - Chạy app thật chế độ giả (UI Automation + PrintWindow chỉ cửa sổ app): thu gọn Site rồi Hàng đợi ⇒ dải 44 px, vùng giữa rộng ra;
    dải Site hiện 5 (site có báo động) / 3 (site có sự cố), dải Hàng đợi 17 / 3; đổi Tiếng Việt + nền Slate khi đang thu gọn ⇒ chữ dọc "Site", "Hàng đợi",
    màu nền `#1B2130`; bấm dải ⇒ mở lại đúng bề rộng cũ (danh sách site 290 px, hàng đợi 390 px trước và sau);
    thu gọn Hàng đợi, đăng xuất rồi đăng nhập lại ⇒ cả hai vùng mở (Q2). Mã thoát 0; log chỉ có cảnh báo dữ liệu giả. `desktop.json` không đổi.
- Commit: `f6b4545` (nhánh `main`, chưa push).
- Chưa kiểm / lý do:
  - Mở lại sau khi **kéo** splitter tới bề rộng khác (UI Automation không kéo được splitter) — cùng cách nhớ bề rộng như hàng nhật ký; chủ dự án thử khi F5.
  - Dải nhấp nháy khi có báo động mới: chưa có luồng realtime (TB-05 / TB-07).

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
