# Phiếu việc — Claude và Codex

Mặc định Claude triển khai, Codex review. Chủ dự án có thể giao Codex triển khai một phiếu cụ thể; người kiểm tra khi đó ghi rõ là Claude. Không để hai công cụ sửa cùng tệp đồng thời.

1. Tạo `docs/tasks/YYYY-MM-DD-viec.md` theo mẫu.
2. Chủ dự án giao “Làm theo docs/tasks/<ten>.md”. Việc giao là phê duyệt phạm vi trong phiếu.
3. Người triển khai tự kiểm và ghi Kết quả. Cần sửa ngoài danh sách thì báo và chờ duyệt bổ sung.
4. Người kiểm tra đối chiếu diff và tiêu chí; review chính thức dùng docs/reviews/README.md.
5. Commit theo mục "Commit" trong `CLAUDE.md` (chỉ nhánh luồng `lane/a` / `lane/b`, sau khi tự kiểm đạt); không push.

```markdown
# [Tên việc] — [Ngày]
Trạng thái: Chờ giao | Đang làm | Chờ kiểm tra | Đạt | Cần sửa
Người triển khai: Claude | Codex
Người kiểm tra: Codex | Claude
## Đọc trước
AGENTS.md, CLAUDE.md và tài liệu liên quan.
## Bối cảnh
## Yêu cầu / tiêu chí nghiệm thu
1. [Hành vi quan sát được]
## Được sửa — CHỈ các tệp này
- [Tệp nguồn và test cụ thể]
- docs/tasks/[tên phiếu].md — người triển khai chỉ ghi Kết quả và trạng thái.
## Không được
- Sửa ngoài phạm vi, tự đổi API/schema/thư viện chưa duyệt, commit ngoài nhánh luồng, push.
## Bẫy liên quan
- [Chọn đúng gotcha từ CLAUDE.md]
## Tự kiểm
- [Lệnh/thao tác, môi trường thử và kết quả mong đợi]
- Kiểm diff đúng phạm vi; UI kiểm cả VI và EN nếu có thay đổi chữ/bố cục.
## Kết quả — người triển khai ghi
- Tệp đã sửa:
- Đã kiểm / kết quả:
- Chưa kiểm / lý do:
## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
```

Không tự chạy test phát thông báo/điều khiển thiết bị thật, xóa/khôi phục dữ liệu hoặc ép dừng CMS đang chạy. Cách build, quy tắc lib/silversea/, quy tắc phụ thuộc và song ngữ theo CLAUDE.md.
