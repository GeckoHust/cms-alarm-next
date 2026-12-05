# LOGIN-MODAL — Hộp đăng nhập nổi trên cửa sổ chính (client WPF)

Người triển khai: **Codex** (2026-12-05). Người review: **Claude**.

## Vòng 1
- Mốc code/kế hoạch: `main` tại `1aeffc9` + thay đổi **chưa commit** của Codex: sửa 8 tệp (`LoginViewModel.cs`, `MainWindow.xaml(.cs)`, `LoginView.xaml(.cs)`,
  hai resx, `LoginViewModelTests.cs`), thêm `LoginWindow.xaml(.cs)`, phiếu `docs/tasks/2026-12-05-login-modal.md`, khối trong `tiendotrienkhai.md`.
  Ngoài phạm vi, không xét: `docs/tasks/TB-17-giao-dien-dang-nhap.md` (phiếu của Claude, chưa commit).
- Phạm vi và tệp chính: phiếu `2026-12-05-login-modal.md` mục "Được sửa". Yêu cầu chủ dự án (chat 2026-12-05): giữ form đăng nhập, hiển thị như một form nhỏ
  trên cửa sổ chính, nội dung theo ảnh mẫu (khung MÁY CHỦ, cấu hình kết nối, mật khẩu hiện / ẩn, nút cyan, chọn ngôn ngữ).
- Tiêu chí nghiệm thu: phiếu mục "Phạm vi đã duyệt", "Bẫy / tự kiểm".
- Điểm cần soi: mật khẩu không lưu / log, xoá khi đóng hộp và khi ẩn lại; chặn đóng khi đang gửi; vòng đời hộp (mở lúc khởi động, X / Esc, mở lại, đăng nhập,
  đăng xuất); không tải trang nghiệp vụ trước xác thực; địa chỉ Server chỉ ghi sau đăng nhập thành công; ngôn ngữ áp và lưu ngay; VI / EN; CRLF / BOM.
- Kiểm chứng đã có / môi trường chạy an toàn: Codex build qua harness `.run/login-modal-preview`, test client 117 / 117. Claude chạy lại build + test toàn solution
  với `--artifacts-path` riêng và chạy app thật chế độ giả (`DOTNET_ENVIRONMENT=Development`) bằng UI Automation; `desktop.json` của chủ dự án sao lưu / trả lại.
