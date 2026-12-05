# Ledger — HT-01 trang Hệ thống

| Mã | Mức | Tóm tắt | Kết luận | Xử lý | Bằng chứng/lý do | Chủ dự án duyệt |
|---|---|---|---|---|---|---|
| S1.1 | P3 | Cấu hình chưa nạp được: form xám, không có dòng giải thích | Đúng | Để sau — gộp vào HT-03 (phiếu HT-03 mục 17b) | `claude-v1.md` S1.1 | Có (2026-12-05) |
| S1.2 | P3 | Chữ VI `System_WriteFailed` khẳng định "Không lưu được" khi kết quả không rõ | Đúng (lỗi câu chữ trong phiếu) | **Đã sửa** (Claude): "Không xác nhận được việc lưu; đã đọc lại dữ liệu." | `claude-v1.md` S1.2; Server.Ui đạt sau sửa | Có (2026-12-05) |
| S1.3 | P3 | Nút chính khi tắt vẫn nền xanh (kiểu dùng chung, có sẵn) | Đúng, ngoài phạm vi HT-01 | Để sau — phiếu giao diện riêng (ghi ở `tiendotrienkhai.md` mục 6) | `claude-v1.md` S1.3 | Có (2026-12-05) |
| S1.4 | — | Chủ dự án: không đặt chữ / nút đăng nhập trong trang (Hệ thống, Người dùng) | Yêu cầu thay đổi | **Đã sửa** (Claude): bỏ nút + chữ khi chưa đăng nhập, giữ dòng "không có quyền"; xoá 4 khoá resx; sửa 2 test | Build 0 cảnh báo; Server.Ui 725 / 725; ảnh `*-locked-*.png` | Có (2026-12-05) |
