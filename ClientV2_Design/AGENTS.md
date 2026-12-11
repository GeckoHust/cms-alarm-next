# Hướng dẫn agent — bộ bàn giao Client V2

Tệp này nằm trong ClientV2_Design và không thay AGENTS.md/CLAUDE.md của repo. Khi triển khai project ở src/Clients, phải đọc tệp này theo MASTER_PROMPT; không giả định phạm vi tự động của AGENTS.md bao trùm thư mục sibling.

1. Trả lời tiếng Việt; identifier tiếng Anh; comment/log tiếng Việt. Không commit/push khi chưa được yêu cầu.
2. Đọc README → SOURCES → UI_APPROVAL → UI_UX_MASTER_DESIGN → DESIGN_SYSTEM → CLIENT_ARCHITECTURE → IMPLEMENTATION_ROADMAP → MASTER_PROMPT. Đọc quy tắc gốc, tiến độ và phiếu của repo.
3. Chỉ phong cách Hybrid được duyệt. 18 màn đang Pending. Ảnh thiếu không được thay bằng ảnh bất kỳ rồi ghi Approved.
4. Phân tích → phương án/phiếu → chờ duyệt → code trong phạm vi → build/test → review → chủ dự án nghiệm thu. Chỉ bỏ chờ khi người dùng đã giao rõ phiếu/sửa luôn trong phạm vi.
5. Tạo mới CMSAlarmNext.Client; giữ nguyên Server, DB, API, client cũ và driver. Không nâng DLL độc quyền, không đọc secret, không dùng thiết bị/dữ liệu thật.
6. Không sửa shared build/package/solution nếu chưa nằm trong phiếu. Không tự xóa file hay thay source ngoài phạm vi.
7. WPF .NET 10 + MVVM ưu tiên; Presentation thuần, DI, state chung; không nghiệp vụ trong code-behind. Không phụ thuộc DB/Server.
8. Mock độc lập, seed/clock ổn định, DEMO mọi cửa sổ; không network, không fallback Real sang fake.
9. Unknown khác false/0; scope rỗng fail-closed; P4 cao nhất; New/Acknowledged/Closed là contract đã kiểm. Không tự thêm state để đẹp UI.
10. Đọc notification/mute/dismiss popup không xử lý vụ. Command Unknown phải đối soát, không tự retry thao tác.
11. Màu/kích thước theo DESIGN_SYSTEM, UI text qua resx VI/EN riêng V2. Giữ CRLF và encoding; không format ngoài phạm vi.
12. Build/test đúng project, artifacts riêng để tránh khóa bin; kiểm lệnh có thật. Không dừng app người dùng. Screenshot chỉ cửa sổ được test.
13. Sau Login/Shell/Home/Dashboard chạy Mock, dừng cho chủ dự án duyệt trước tiếp module.
14. Ghi Kết quả theo docs/tasks/README.md; review theo docs/reviews/README.md; không báo ứng dụng xong khi chưa build thành công.
15. Không giao agent khác phần logic/quyền/tương tranh. Chỉ giao việc UI nhỏ nếu thực sự được chỉ định; tuân phạm vi và kiểm diff.
