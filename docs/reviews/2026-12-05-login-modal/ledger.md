# Ledger — LOGIN-MODAL hộp đăng nhập nổi

| Mã | Mức | Tóm tắt | Kết luận | Xử lý | Bằng chứng/lý do | Chủ dự án duyệt |
|---|---|---|---|---|---|---|
| S1.1 | P3 | Esc khi danh sách ngôn ngữ đang mở đóng luôn cả hộp | Đúng (harness đối chứng tái hiện với cách cũ) | **Đã sửa** (Claude): `LoginWindow` bắt Esc ở `KeyDown`, chỉ đóng khi `!e.Handled` | Harness: Esc #1 chỉ đóng danh sách, hộp + mật khẩu còn; Esc #2 đóng hộp, xoá mật khẩu; đang gửi không đóng | Có (2026-12-05) |
| S1.2 | P3 | Hai ô nhập khác kiểu; nút nền cửa sổ chính khác màu; hai banner DEMO khác chữ | Đúng | **Đã sửa** ý ô nhập (Claude): ô Tên đăng nhập / Mật khẩu / ô hiện mật khẩu dùng chung kiểu "trần" trong khung (icon trái, viền cyan khi đang nhập). Nút nền và banner: Để sau (TB-17 Q1 / Q2) | Ảnh app thật `shots-fix/01-dialog-vi.png`, `02-revealed.png` | Có (2026-12-05) |
| S1.3 | P3 | Luồng hộp ở code-behind; XAML khác quy ước, màu viết cứng; 2 khoá resx thừa | Đúng | **Đã sửa** (Claude): xoá `Login_ServerAddress_Hint`, `Login_FakeApiNotice` (VI + EN); `LoginView.xaml`, `LoginWindow.xaml` thụt 4 dấu cách, có chú thích, kiểu nút / ô gom vào tài nguyên. `ILoginDialog`: Để sau | Build 0 cảnh báo; client 117 / 117 (gồm khớp khoá resx VI = EN) | Có (2026-12-05) |
| S1.4 | P3 | Tệp tạm `…_lcl1rrhp_wpftmp.csproj` sót trong thư mục project | Đúng | **Đã sửa** (Claude): xoá tệp | `git status` không còn tệp | Có (2026-12-05) |
