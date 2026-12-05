# TB-16 — Chế độ toàn màn hình cho trực ban giám sát — 2026-12-05

Trạng thái: Chờ giao (phương án đề xuất — chờ chủ dự án duyệt Q1–Q4)
Loại: Tính năng (giao diện)
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`docs/Ke-hoach-client-truc-ban.md` mục 1.2; phiếu `TB-15-thu-gon-vung-site-hang-doi.md` (thu gọn vùng), `TB-14-cai-dat-mau-nen.md`
(bẫy `FluentWindow` ghi đè `Background`).

## Bối cảnh
Chủ dự án yêu cầu 2026-12-05 (ảnh màn trực ban, khoanh toàn bộ vùng dưới thanh công cụ — hai dải đã thu gọn, vùng giữa, nhật ký):
"có chế độ full màn hình cho trực ban giám sát".

Hiện trạng: `MainWindow.xaml` là `ui:FluentWindow` (`ExtendsContentIntoTitleBar`, góc bo `Round`), 4 hàng: `ui:TitleBar` (tên app + nút cửa sổ, ~32 px)
→ banner DEMO → thanh công cụ (trạng thái Server, phần đầu trang trực ban: số báo động mới / Tắt tiếng / Tra cứu, người dùng, Đăng xuất, Cài đặt)
→ trang. Phóng to cửa sổ vẫn còn thanh tiêu đề và taskbar Windows (~32 + ~48 px). WPF-UI 4.3.0 không có API toàn màn hình.

## Phương án (đề xuất)
Toàn màn hình **theo cửa sổ** (như F11 trình duyệt / VMS), không đổi bố cục bên trong:
```
 Thường:                                      Toàn màn hình:
┌ CMS Alarm Next            ─ □ ✕ ┐ (tiêu đề) ┌ DEMO … (giữ nếu dữ liệu giả)        ┐
│ DEMO …                           │           │ ● Server · 🔔 16 · Tắt tiếng · Tra cứu  admin ⏻ ⚙ ⤡ │
│ ● Server · 🔔 16 …    admin ⏻ ⚙ ⤢│           │ »│        vùng giữa         │«   │
│ »│      vùng giữa         │«     │           │  │   (cao thêm ~80 px)      │    │
│ Nhật ký                          │           │ Nhật ký                          │
└──────────────────────────────────┘           └──────────────────────────────────┘ (che cả taskbar)
 taskbar Windows
```
- Bật / tắt: nút ⤢ trên thanh công cụ (cạnh Cài đặt, tooltip "Toàn màn hình (F11)" / "Thoát toàn màn hình (F11)") và phím **F11**; **Esc** cũng thoát.
- Toàn màn hình: cửa sổ phủ **đúng màn hình đang chứa nó** (kể cả vị trí taskbar), ẩn `ui:TitleBar`, không bo góc, không kéo giãn được.
  Không đặt `Topmost` (Alt+Tab / ứng dụng khác vẫn lên được).
- **Giữ** banner DEMO (bắt buộc) và **thanh công cụ** — trạng thái kết nối Server và số báo động mới là thông tin an toàn, không được giấu.
- Các vùng Site / Hàng đợi / Nhật ký giữ nguyên trạng thái hiện tại; muốn rộng hơn thì thu gọn bằng TB-15.
- Thoát: về đúng vị trí / kích thước / trạng thái (thường hoặc phóng to) trước khi vào.
- Trạng thái nằm ở ViewModel (`MainViewModel.IsFullScreen`, lệnh bật / tắt) để test được; áp lên cửa sổ ở code-behind / dịch vụ cửa sổ (Presentation không biết WPF).

## Câu hỏi cho chủ dự án
- **Q1.** Phạm vi ẩn: **(A, đề xuất)** chỉ ẩn thanh tiêu đề Windows + taskbar, giữ thanh công cụ; (B) như A và **tự thu gọn** Site / Hàng đợi / Nhật ký khi vào,
  trả lại khi ra; (C) ẩn luôn thanh công cụ — chỉ còn vùng khoanh trong ảnh (không đề xuất: mất trạng thái Server / số báo động mới trên đầu).
- **Q2.** Phím: **F11** bật / tắt + **Esc** thoát (đề xuất)? Esc dễ bấm nhầm nhưng chỉ làm thoát toàn màn hình, không mất dữ liệu.
- **Q3.** Nhớ toàn màn hình cho lần mở app sau? Đề xuất **không** ở phiếu này (như TB-15); máy trực chuyên dụng cần mở sẵn toàn màn hình thì làm tuỳ chọn
  "Mở ở toàn màn hình" trong Cài đặt ở phiếu sau.
- **Q4.** Đăng xuất khi đang toàn màn hình: **thoát toàn màn hình** (đề xuất — màn Đăng nhập ở cửa sổ thường, nút toàn màn hình chỉ hiện khi đã đăng nhập)?

## Yêu cầu / tiêu chí nghiệm thu (theo đề xuất A)
1. Sau đăng nhập, thanh công cụ có nút toàn màn hình (tooltip VI + EN); F11 cùng tác dụng.
2. Bật ⇒ cửa sổ phủ toàn bộ màn hình đang chứa nó (che taskbar), không còn thanh tiêu đề, không bo góc; banner DEMO và thanh công cụ vẫn hiện; icon nút đổi thành "thoát".
3. Tắt (nút / F11 / Esc) ⇒ về đúng vị trí, kích thước, trạng thái phóng to trước đó.
4. Đúng trên màn hình phụ và DPI khác 100 % (phủ đúng màn hình đó, không tràn sang màn hình kế bên).
5. Thu gọn / mở vùng (TB-15), đổi ngôn ngữ / bộ nền (TB-14), mở hộp Cài đặt khi đang toàn màn hình vẫn đúng.
6. Đăng xuất ⇒ thoát toàn màn hình (Q4); mở app lại ⇒ cửa sổ thường (Q3).

## Được sửa — CHỈ các tệp này (dự kiến)
- `src/Clients/CmsAlarmNext.Desktop.Presentation/MainViewModel.cs` (`IsFullScreen`, lệnh bật / tắt / thoát, thoát khi đăng xuất)
- `src/Clients/CmsAlarmNext.Desktop/MainWindow.xaml`, `MainWindow.xaml.cs` (nút, phím F11 / Esc, ẩn `TitleBar`, áp trạng thái lên cửa sổ)
- `src/Clients/CmsAlarmNext.Desktop/Services/WindowFullScreen.cs` (mới — lấy vùng màn hình, lưu / trả vị trí cửa sổ)
- `src/Clients/CmsAlarmNext.Desktop/Resources/Strings.resx`, `Strings.en-US.resx` (`Shell_FullScreen`, `Shell_ExitFullScreen`)
- `tests/CmsAlarmNext.Desktop.Presentation.Tests/MainViewModelTests.cs`
- `docs/Ke-hoach-client-truc-ban.md` (dòng TB-16), `tiendotrienkhai.md`, phiếu này.

## Không được
- Đổi bố cục màn trực ban / cách thu gọn vùng; ẩn banner DEMO; đặt `Topmost`; thêm gói NuGet; lưu trạng thái vào `desktop.json` (Q3).
- Commit khi chủ dự án chưa yêu cầu; push.

## Bẫy liên quan
- `FluentWindow` dùng `WindowChrome`: phóng to kiểu thường bị giới hạn trong vùng làm việc (chừa taskbar) và có viền tràn ~8 px. Cách chắc chắn:
  `WindowState = Normal` rồi đặt `Left/Top/Width/Height` = vùng **màn hình** (`MonitorFromWindow` + `GetMonitorInfo.rcMonitor`), đổi pixel → DIP theo DPI
  của màn hình đó (manifest PerMonitorV2). Thử cách `Maximized` + `ResizeMode=NoResize` trước; không phủ đúng thì dùng cách đặt vùng.
- Góc bo Windows 11 (`WindowCornerPreference="Round"`): đặt lại `DoNotRound` khi toàn màn hình, trả `Round` khi thoát — kiểm việc đổi lúc chạy có áp ngay không.
- Đổi độ phân giải / rút màn hình khi đang toàn màn hình: áp lại vùng (`SystemEvents.DisplaySettingsChanged`) hoặc thoát; không để cửa sổ lơ lửng ngoài màn hình.
- Thu nhỏ (Win+D) rồi mở lại ⇒ vẫn toàn màn hình.
- Esc: hộp thoại / ô nhập đang mở xử lý trước (`IsCancel`), không thoát nhầm khi đang đóng hộp Cài đặt.
- Mọi cửa sổ mới vẫn gọi `ThemeService.UseThemeBackground` (TB-14). Gotcha 5 / 6: `--artifacts-path`, PrintWindow chỉ cửa sổ app, CRLF,
  sao lưu / trả `desktop.json` của chủ dự án khi chạy thử.

## Tự kiểm
- `dotnet build CmsAlarmNext.sln --artifacts-path <tạm>` 0 cảnh báo; `dotnet test` client + toàn sln xanh.
- Test VM: mặc định không toàn màn hình; bật / tắt; lệnh thoát khi đang thường không đổi gì; đăng xuất ⇒ thoát; nút chỉ dùng được khi đã đăng nhập.
- Chạy app chế độ giả: bật / tắt bằng nút (UI Automation); đo kích thước cửa sổ = kích thước màn hình; ra đúng kích thước cũ (thường và phóng to);
  chụp VI / EN. F11 / Esc, màn hình phụ, DPI 150 %: chủ dự án thử khi F5 (UI Automation không gửi phím; máy dev một màn hình).

## Kết quả — người triển khai ghi
- Tệp đã sửa:
- Đã kiểm / kết quả:
- Commit:
- Chưa kiểm / lý do:

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
