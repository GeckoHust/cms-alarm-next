# Review vòng 1 — LOGIN-MODAL hộp đăng nhập nổi (Codex triển khai) — 2026-12-05

Người review: **Claude**. Mã mục `S1.x` (Claude rà, theo `docs/reviews/README.md`).

Phạm vi và mốc đã xem: `main` `1aeffc9` + thay đổi chưa commit của Codex theo `scope.md` — đọc toàn bộ `LoginWindow.xaml(.cs)`, `LoginView.xaml(.cs)`,
diff `MainWindow.xaml(.cs)`, `LoginViewModel.cs`, resx, test; chạy app thật chế độ giả hai lượt (bắt đầu EN và VI).

Kết luận: **0 P0, 0 P1, 0 P2, 4 P3**. Đạt yêu cầu "form đăng nhập nhỏ trên cửa sổ chính" và tiêu chí phiếu (trừ phần chưa kiểm ghi dưới).
Đủ điều kiện dừng review sau khi chủ dự án quyết các mục P3.

## Đã đối chiếu, đúng

- Phạm vi: `git status` chỉ chạm tệp mục "Được sửa" + phiếu + `tiendotrienkhai.md`; không đổi `IAuthenticationService` / xác thực / `ServerEndpoint`, không gói mới.
  Ngoài phạm vi có tệp tạm build sót lại (S1.4).
- Vòng đời hộp (`MainWindow.xaml.cs`): mở app ⇒ `Loaded` đưa `ShowLogin` vào hàng đợi dispatcher ⇒ hộp modal `Owner = MainWindow`; chỉ một hộp (`_loginWindow`);
  trang trực ban chỉ tạo sau `LoggedIn` (không tải dữ liệu trước xác thực); đăng nhập xong `CurrentPage` đổi ⇒ `Complete()` đóng hộp;
  đăng xuất ⇒ trang Đăng nhập mới ⇒ hộp hiện lại; cửa sổ chính đã đóng ⇒ không mở hộp (`_closed`).
- Đóng khi đang gửi: `OnClosing` huỷ nếu `IsBusy && !_completed` — kết quả đăng nhập không về một hộp đã đóng; `Complete()` đặt `_completed` trước `DialogResult`.
- Mật khẩu: không binding, không log, không ghi tệp; `Closed` và `Unloaded` đều xoá cả hai ô + `LoginViewModel.Password`; ẩn lại thì ô hiện bị xoá
  (`OnRevealChanged`); cờ `_syncingPassword` chặn vòng lặp đồng bộ hai ô.
- Địa chỉ Server: vẫn qua `ServerEndpoint.TryParse` khi bấm Đăng nhập; chỉ `_preferences.Update` sau đăng nhập thành công (chữ gợi ý nói đúng điều này).
- Ngôn ngữ: `LoginViewModel.Language` chỉ nhận `vi` / `en`, không ghi khi không đổi; đổi từ nơi khác (Cài đặt) thì `PropertyChanged` báo lại binding.
- Chữ: 9 khoá mới có ở cả hai resx; UTF-8 giữ nguyên BOM / không BOM như cũ; tệp sửa và tệp mới đều CRLF; `git diff --check` sạch.

## Mục phát hiện

### S1.1 [P3] Esc khi danh sách ngôn ngữ đang mở đóng luôn cả hộp đăng nhập
- Vị trí: `Views/LoginWindow.xaml.cs` — `PreviewKeyDown` của cửa sổ bắt `Key.Escape` rồi `Close()`.
- Kịch bản: mở ô chọn ngôn ngữ → bấm Esc để đóng danh sách → sự kiện Preview (đi từ cửa sổ xuống) tới cửa sổ trước `ComboBox` ⇒ cả hộp đóng, mật khẩu đã gõ bị xoá,
  phải bấm "Đăng nhập" trên cửa sổ chính để mở lại và gõ lại mật khẩu.
- Bằng chứng: đọc code (thứ tự sự kiện định tuyến WPF: `PreviewKeyDown` của Window chạy trước `ComboBox.OnKeyDown`). Chưa thử bằng phím thật (UI Automation không gửi phím).
- Khả năng xảy ra: thỉnh thoảng; không mất dữ liệu ngoài mật khẩu đang gõ.
- Đề xuất: bắt Esc ở `KeyDown` (sự kiện nổi lên) và chỉ đóng khi `!e.Handled` — `ComboBox` đang mở đã tự xử lý Esc. Vài dòng.

### S1.2 [P3] Hình thức chưa đồng nhất giữa các ô và với cửa sổ chính
- Vị trí: `Views/LoginView.xaml` (ô Tên đăng nhập, ô Mật khẩu); `MainWindow.xaml` (nền khi chưa đăng nhập, banner).
- Kịch bản / bằng chứng (ảnh app thật, PrintWindow):
  - Ô Tên đăng nhập là `ui:TextBox` có nền riêng và gạch dưới cyan của WPF-UI nằm chồng trong viền khung; ô Mật khẩu là `PasswordBox` có khối nền tối
    không phủ hết khung (chừa icon và nút mắt) — hai ô cạnh nhau trông khác kiểu (ảnh `01-dialog-vi.png`, `02-revealed.png`).
  - Nút "Đăng nhập" trên nền cửa sổ chính dùng màu nhấn mặc định (xanh nhạt), khác nút cyan trong hộp (`03-shell-after-close.png`).
  - Cửa sổ chính vẫn hiện banner DEMO cũ ("DEMO · DỮ LIỆU GIẢ — chế độ thử…") phía sau hộp có banner mới ("CHẾ ĐỘ DEMO — Dữ liệu mô phỏng…").
- Khả năng xảy ra: thường, chỉ là hiển thị.
- Đề xuất: sửa ý đầu (cho hai ô cùng một kiểu: bỏ nền / gạch dưới riêng của ô, nền trong suốt cho `PasswordBox`); hai ý sau theo quyết định màu nhấn / banner
  toàn app (phiếu TB-17 Q1, Q2 — chưa làm), không chặn LOGIN-MODAL.

### S1.3 [P3] Bảo trì: luồng hộp ở code-behind, XAML khác quy ước, khoá resx thừa
- Vị trí: `MainWindow.xaml.cs` (`ShowLogin`, `OnPageChanged`); `LoginView.xaml`, `LoginWindow.xaml`; resx.
- Bằng chứng:
  - Quyết định "khi nào mở lại hộp" nằm trong code-behind, không test tự động được — khác mẫu `ISettingsDialog` (TB-14) dùng dịch vụ hộp thoại để test ViewModel.
  - Hai tệp XAML thụt 1 dấu cách, nhiều phần tử trên một dòng; các XAML khác của client thụt 4 dấu cách. Màu viết cứng (`#00D9EF`, `#707386`, `#454858`, `#6B4B15`…)
    trong view thay vì brush ở `App.xaml`.
  - `Login_ServerAddress_Hint`, `Login_FakeApiNotice` không còn được dùng ở đâu.
- Khả năng xảy ra: — (bảo trì).
- Đề xuất: xoá hai khoá thừa và định dạng lại hai tệp XAML (rẻ, không đổi hành vi); chuyển luồng hộp sang dịch vụ `ILoginDialog` + test — để sau.

### S1.4 [P3] Tệp tạm build sót trong thư mục project
- Vị trí: `src/Clients/CmsAlarmNext.Desktop/CmsAlarmNext.Desktop_lcl1rrhp_wpftmp.csproj` (chưa theo dõi, ghi lúc 17:20:57 — trùng lần build của Codex).
- Kịch bản: lỡ `git add` cả thư mục ⇒ commit tệp rác; chạy `dotnet build` trong thư mục `CmsAlarmNext.Desktop` không chỉ tên project ⇒ lỗi MSB1011 (nhiều tệp project).
- Bằng chứng: lần build của Claude tạo `…_wnur21jr_wpftmp` trong thư mục artifacts riêng và tự dọn; tệp `lcl1rrhp` ở thư mục nguồn là của một lần build bị ngắt.
- Đề xuất: xoá tệp (cần chủ dự án đồng ý); khi commit chỉ `git add` từng đường dẫn trong phiếu.

## Đã nghi, kiểm lại thấy không phải lỗi
- Hộp 480 × 650 thiếu chỗ (ô ngôn ngữ chạm đáy ở ảnh harness của Codex): trên app thật **không tràn** (cuộn dọc: không cần, 100 % nhìn thấy) ở cả VI và EN;
  chỉ cuộn khi mở "Cấu hình kết nối" (86 % nhìn thấy) — có `ScrollViewer`, chấp nhận được.

## Kiểm chứng đã chạy / chưa kiểm

Claude chạy ngoài môi trường của Codex (2026-12-05, `--artifacts-path %TEMP%\cmsnext-loginreview`):

- `dotnet build CmsAlarmNext.sln` — **0 cảnh báo, 0 lỗi**.
- `dotnet test CmsAlarmNext.sln --no-build` — **đạt hết**: client 117, MapView 78, Core 598, Infrastructure 285, DeviceGateway 63, Server.Ui 725.
- App thật chế độ giả, UI Automation + PrintWindow chỉ cửa sổ app, hai lượt (bắt đầu EN, bắt đầu VI):
  1. Mở app ⇒ hộp "Đăng nhập" / "Sign in" 480 × 650 tự hiện, cửa sổ chính bị khoá (modal).
  2. Gõ tên + mật khẩu, bật hiện ⇒ ô hiện đúng mật khẩu; ẩn lại ⇒ ô hiện biến mất.
  3. Đóng (X) ⇒ cửa sổ chính mở khoá, nền có nút "Đăng nhập"; mở lại ⇒ tên giữ nguyên, mật khẩu **rỗng**.
  4. Chọn English trong hộp (lượt VI) ⇒ tiêu đề hộp đổi ngay, `desktop.json` ghi `language: en`.
  5. Mở "Cấu hình kết nối" ⇒ ô địa chỉ + gợi ý; nội dung cuộn được.
  6. Đăng nhập ⇒ hộp đóng, vào màn trực ban; 7. Đăng xuất ⇒ hộp hiện lại. Đóng app mã thoát 0; log chỉ có cảnh báo dữ liệu giả.
  - `desktop.json` của chủ dự án sao lưu trước, trả lại sau mỗi lượt (so băm khớp).

Chưa kiểm:
- Phím thật: Enter = Đăng nhập, Esc (kể cả S1.1), Tab — UI Automation không gửi phím.
- Đóng hộp khi đang gửi: đăng nhập giả trả ngay, không giữ được trạng thái đang gửi qua UI Automation (đã đối chiếu bằng code).
- Gõ tiếng Việt (IME), DPI 125–200 %, đa màn hình, Server thật.

## Câu hỏi
- Không có.
