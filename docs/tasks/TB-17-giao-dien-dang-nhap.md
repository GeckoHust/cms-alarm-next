# TB-17 — Làm lại giao diện màn Đăng nhập theo ảnh mẫu — 2026-12-05

Trạng thái: Chờ giao (phương án đề xuất — chờ chủ dự án duyệt Q1–Q5)
Loại: Tính năng (giao diện)
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`docs/Ke-hoach-client-truc-ban.md` mục 1.4, 2.1; phiếu `TB-01-wpf-nen-fluent.md` (đăng nhập, địa chỉ Server, tuỳ chọn), `TB-14-cai-dat-mau-nen.md`
(ngôn ngữ trong Cài đặt, bộ nền, bẫy `FluentWindow`).

## Bối cảnh
Chủ dự án gửi ảnh mẫu 2026-12-05: "tôi muốn cập nhật giao diện phần login như này".

| Phần | Hiện tại | Ảnh mẫu |
|---|---|---|
| Banner DEMO | `ui:InfoBar` Warning, có lề, icon; "DEMO · DỮ LIỆU GIẢ — chế độ thử, không kết nối Server thật…" | Dải hổ phách **sát mép**, không icon: **"CHẾ ĐỘ DEMO"** + "Dữ liệu mô phỏng — không dùng để giám sát thực tế." |
| Thanh công cụ (chip Server, nút Cài đặt) | Hiện cả ở màn Đăng nhập | **Không có** |
| Đầu thẻ | Khiên nhỏ + "Đăng nhập"; dòng cảnh báo giả màu cam | Khiên lớn + **"CMS Alarm Next"** + phụ đề "Đăng nhập hệ thống giám sát báo động" |
| Địa chỉ Server | Ô nhập sửa trực tiếp | Khung **MÁY CHỦ** + chip "Mô phỏng", địa chỉ **chỉ đọc**, liên kết **"⚙ Cấu hình kết nối"** |
| Mật khẩu | `PasswordBox` WPF trơn | Icon ổ khoá + nút **con mắt** hiện / ẩn |
| Gợi ý giả | Dòng cam trên đầu thẻ | "Demo: nhập tài khoản và mật khẩu bất kỳ." dưới ô mật khẩu |
| Nút Đăng nhập | Primary, màu nhấn mặc định WPF-UI | Nút lớn **xanh ngọc (cyan)**, chữ tối; ô đang nhập viền cyan cả 4 cạnh |
| Ngôn ngữ | Chỉ trong hộp Cài đặt (TB-14) | Ô chọn **"Tiếng Việt ▾"** dưới thẻ |
| Thẻ | Rộng 344 px | Rộng ~550 px, ô nhập cao ~48 px |

## Phương án (đề xuất)
- **Banner DEMO** chung cho cả app (Đăng nhập và màn trực ban): `Border` sát mép thay `ui:InfoBar`, nền hổ phách đặc, chữ sáng; luôn hiện khi dữ liệu giả.
- **Màn Đăng nhập** ẩn hàng thanh công cụ; trạng thái máy chủ chuyển vào khung MÁY CHỦ.
- **Thẻ:** khiên `ShieldCheckmark` lớn màu xanh trạng thái tốt, tên app, phụ đề; khung MÁY CHỦ (nhãn, chip, icon máy chủ + địa chỉ, liên kết Cấu hình kết nối);
  nhãn đậm + ô Tên đăng nhập (icon người); ô Mật khẩu `ui:PasswordBox` (icon khoá, nút hiện / ẩn); gợi ý demo; lỗi; nút Đăng nhập lớn + vòng chờ khi đang gửi.
- **Cấu hình kết nối:** hộp thoại nhỏ (FluentWindow như Cài đặt) — ô địa chỉ, kiểm định dạng như hiện nay (`ServerEndpoint.TryParse`), Hủy / Lưu.
- **Ngôn ngữ:** ô chọn dưới thẻ, đổi ngay mọi chữ; hộp Cài đặt (sau đăng nhập) vẫn giữ mục ngôn ngữ.
- Giữ **phông Segoe UI** (ảnh mẫu dùng phông khác; không nhúng phông, không thêm gói). Mật khẩu vẫn không binding, không log, không lưu tệp.
- ViewModel (`LoginViewModel`, `ConnectionSettingsViewModel` mới) giữ logic để test; hộp thoại qua `IConnectionDialog` (như `ISettingsDialog`).

## Câu hỏi cho chủ dự án
- **Q1. Màu nhấn cyan:** **(A, đề xuất)** đặt cố định màu nhấn cyan (~`#00E5FF`, lấy theo ảnh) cho **toàn app** — nút chính, ô đang nhập, liên kết,
  tab đang chọn ở màn trực ban cũng đổi theo (đồng bộ VMS Pro); (B) chỉ màn Đăng nhập.
- **Q2. Banner DEMO kiểu mới** dùng cho cả màn trực ban, đổi chữ theo ảnh (đề xuất: có — một banner chung). EN: "DEMO MODE — Simulated data — not for real monitoring."
- **Q3. Lưu địa chỉ:** bấm **Lưu** trong Cấu hình kết nối ⇒ dùng ngay **và ghi luôn** vào `desktop.json` (đề xuất — đã có nút Lưu rõ ràng);
  hay giữ luật cũ "chỉ ghi khi đăng nhập thành công" (gõ nhầm không bị nhớ)? Nút "Kiểm tra kết nối": đề xuất để GĐ C2 (khi có API thật).
- **Q4. Chip trong khung MÁY CHỦ:** chế độ giả ⇒ "Mô phỏng"; nối Server thật ⇒ chip trạng thái kết nối (chấm màu + "Đã kết nối" / "Không liên lạc được"…)
  lấy từ theo dõi Server hiện có (đề xuất), vì thanh công cụ đã ẩn ở màn này.
- **Q5. Ngôn ngữ ở màn Đăng nhập:** đổi ⇒ **lưu luôn** (đề xuất). Nút Cài đặt (màu nền) **không** có ở màn Đăng nhập (theo ảnh) — đồng ý?

## Yêu cầu / tiêu chí nghiệm thu (theo đề xuất)
1. Màn Đăng nhập đúng bố cục ảnh mẫu ở VI và EN; không còn hàng thanh công cụ; banner DEMO sát mép khi dữ liệu giả, ẩn khi thật.
2. Khung MÁY CHỦ hiện địa chỉ đang dùng và chip đúng chế độ (Q4); "Cấu hình kết nối" mở hộp thoại, địa chỉ sai báo lỗi tại chỗ,
   Hủy không đổi gì, Lưu cập nhật địa chỉ (và tệp theo Q3).
3. Ô mật khẩu: icon khoá, nút con mắt hiện / ẩn; Enter = Đăng nhập; con trỏ vào ô Tên đăng nhập khi mở màn.
4. Gợi ý demo chỉ hiện khi dữ liệu giả; lỗi đăng nhập hiện dưới ô mật khẩu, đổi ngôn ngữ thì lỗi đổi theo.
5. Chọn ngôn ngữ dưới thẻ đổi ngay mọi chữ, khởi động lại vẫn giữ (Q5).
6. Màu nhấn theo Q1; nút chính chữ tối trên nền cyan đọc rõ; bộ nền TB-14 (Navy…) vẫn đúng.
7. Đăng nhập → màn trực ban như cũ (thanh công cụ hiện lại); đăng xuất → về màn Đăng nhập mới.

## Được sửa — CHỈ các tệp này (dự kiến)
- `src/Clients/CmsAlarmNext.Desktop.Presentation/LoginViewModel.cs`, `MainViewModel.cs` (truyền phụ thuộc mới cho trang Đăng nhập)
- `src/Clients/CmsAlarmNext.Desktop.Presentation/Connection/ConnectionSettingsViewModel.cs` (mới, kèm `IConnectionDialog`)
- `src/Clients/CmsAlarmNext.Desktop/Views/LoginView.xaml`, `LoginView.xaml.cs`
- `src/Clients/CmsAlarmNext.Desktop/Views/ConnectionWindow.xaml`, `ConnectionWindow.xaml.cs`, `Services/ConnectionDialog.cs` (mới)
- `src/Clients/CmsAlarmNext.Desktop/MainWindow.xaml` (banner, ẩn thanh công cụ khi chưa đăng nhập)
- `src/Clients/CmsAlarmNext.Desktop/App.xaml`, `App.xaml.cs` (brush banner, màu nhấn theo Q1, đăng ký hộp thoại)
- `src/Clients/CmsAlarmNext.Desktop/Resources/Strings.resx`, `Strings.en-US.resx`
- `tests/CmsAlarmNext.Desktop.Presentation.Tests/LoginViewModelTests.cs`, `MainViewModelTests.cs`, `Fakes.cs`
- `docs/Ke-hoach-client-truc-ban.md` (dòng TB-17), `tiendotrienkhai.md`, phiếu này.

## Không được
- Đổi luồng đăng nhập / xác thực, chặn giả hai lớp (TB-01); lưu hay log mật khẩu; binding mật khẩu vào tệp.
- Đổi bố cục màn trực ban (ngoài banner và màu nhấn theo Q1 / Q2); thêm gói NuGet / phông chữ.
- Commit khi chủ dự án chưa yêu cầu; push.

## Bẫy liên quan
- `ui:PasswordBox` (WPF-UI 4.3.0) kế thừa `TextBox`, giữ mật khẩu dạng chuỗi (khác `PasswordBox` WPF dùng `SecureString`) — VM vốn đã giữ chuỗi; kiểm
  dán, xoá giữa chuỗi, gõ tiếng Việt (IME) và sao chép không lộ mật khẩu thật khi đang ẩn.
- Màu nhấn: `ApplicationAccentColorManager.Apply` (không phải `ApplicationThemeManager.Apply`) — kiểm không ghi đè các khoá nền TB-14; chữ trên nền cyan phải tối.
- Viền ô đang nhập kiểu WPF-UI chỉ là gạch dưới màu nhấn — viền 4 cạnh cần style riêng cho màn Đăng nhập.
- Hộp thoại mới gọi `ThemeService.UseThemeBackground` trong `OnSourceInitialized` (TB-14); `Owner` = cửa sổ chính.
- Ẩn thanh công cụ theo `IsLoggedIn` — phần đầu trang trực ban (`OperatorHeaderView`) vẫn nằm trong hàng đó, hiện lại sau đăng nhập.
- Gotcha 5 / 6: `--artifacts-path`, PrintWindow chỉ cửa sổ app, CRLF; sao lưu / trả `desktop.json` của chủ dự án khi chạy thử.

## Tự kiểm
- `dotnet build CmsAlarmNext.sln --artifacts-path <tạm>` 0 cảnh báo; `dotnet test` client + toàn sln xanh; `ResxParityTests` (VI = EN).
- Test VM: chip theo chế độ; mở Cấu hình kết nối — Hủy không đổi, Lưu địa chỉ hợp lệ cập nhật endpoint (+ tệp theo Q3), địa chỉ sai báo lỗi và không đổi;
  đổi ngôn ngữ ở màn Đăng nhập áp + lưu; gợi ý demo chỉ khi giả.
- Chạy app chế độ giả (UI Automation + PrintWindow): chụp màn Đăng nhập VI / EN, so với ảnh mẫu; mở / hủy / lưu Cấu hình kết nối; hiện / ẩn mật khẩu;
  đăng nhập → màn trực ban; đăng xuất → màn Đăng nhập.

## Kết quả — người triển khai ghi
- Tệp đã sửa:
- Đã kiểm / kết quả:
- Commit:
- Chưa kiểm / lý do:

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
