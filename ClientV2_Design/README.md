# CMS Alarm Next Client V2 — Bộ bàn giao thiết kế
Phiên bản tài liệu: 1.0 · Ngày: 2026-12-10 · Project đích: CMSAlarmNext.Client.

## Trạng thái bàn giao
Đã tổng hợp nội dung truy xuất được từ chat “Tư vấn Dashboard Codex”, yêu cầu đóng gói hiện tại và đối chiếu ràng buộc repo. Đây là bộ đặc tả để lập phiếu và triển khai Client mới theo từng cổng duyệt; không phải bằng chứng giao diện đã nghiệm thu.

**Đã duyệt định hướng Hybrid. Chưa duyệt chi tiết 18 màn hình. Không thu được tệp ảnh Hybrid gốc.** Xem [UI_APPROVAL.md](UI_APPROVAL.md) và [danh sách ảnh thiếu](UI_REFERENCE/MISSING_IMAGES.md). Không có ảnh giả thay thế trong gói.

## Cách giải nén và giao việc
1. Giải nén ZIP vào thư mục gốc Solution. ZIP có một thư mục cấp đầu `ClientV2_Design/`; không ghi đè AGENTS.md hoặc CLAUDE.md của repo.
2. Đọc bộ tài liệu này; thư mục thiết kế không phải project nguồn và không cần thêm vào solution để chạy.
3. Giao Codex nội dung [MASTER_PROMPT.md](MASTER_PROMPT.md). Trước mắt chỉ khảo sát và lập phiếu; chờ duyệt phạm vi code theo quy tắc repo.
4. Sau khi duyệt phiếu đầu, Codex tạo project mới và hoàn thiện Login, Main Shell, Home Launcher, Dashboard ở Mock Mode; dừng để chủ dự án duyệt.
5. Bổ sung ảnh gốc vào UI_REFERENCE khi có; ghi nguồn, theme, phiên bản và trạng thái duyệt. Không đổi cờ duyệt chỉ vì đã bổ sung ảnh.

## Các tài liệu
| Tệp | Nguồn chuẩn cho |
|---|---|
| [MASTER_PROMPT.md](MASTER_PROMPT.md) | Lệnh giao việc và điều kiện dừng |
| [UI_UX_MASTER_DESIGN.md](UI_UX_MASTER_DESIGN.md) | 18 màn hình, 37 chức năng con, hành vi và điều hướng |
| [DESIGN_SYSTEM.md](DESIGN_SYSTEM.md) | Token, kích thước, theme, component |
| [CLIENT_ARCHITECTURE.md](CLIENT_ARCHITECTURE.md) | Phụ thuộc, service, state, mock và tích hợp |
| [IMPLEMENTATION_ROADMAP.md](IMPLEMENTATION_ROADMAP.md) | Giai đoạn, đầu ra, kiểm thử và cổng duyệt |
| [UI_APPROVAL.md](UI_APPROVAL.md) | Bằng chứng phê duyệt, checklist, quyết định còn mở |
| [AGENTS.md](AGENTS.md) | Hướng dẫn cho agent đọc bộ bàn giao |
| [UI_REFERENCE/MISSING_IMAGES.md](UI_REFERENCE/MISSING_IMAGES.md) | Danh mục hình chưa có |
| [CONSISTENCY_REPORT.md](CONSISTENCY_REPORT.md) | Đối chiếu mâu thuẫn và kết quả kiểm gói |
| [SOURCES.md](SOURCES.md) | Căn cứ và giới hạn truy xuất |
| SHA256SUMS.txt | SHA-256 các tệp nội dung trước đóng ZIP |

## Phạm vi bất biến
- C# .NET 10, ưu tiên WPF + MVVM; Hybrid Navigation = Header + Sidebar thu gọn + Home Launcher + Workspace Tabs + Content + Notification Center + Status Bar.
- Dark mặc định, Light tùy chọn; VI/EN; Mock Service độc lập, DEMO MODE hiển thị liên tục.
- Không sửa Server, Database, API Contract, Client cũ, driver hoặc DLL độc quyền. Không nối thiết bị thật hay dữ liệu thật.
- Không tự commit/push. Các thay đổi solution và cấu hình build dùng chung cần nằm trong phiếu được duyệt.
- Đề xuất mới trong bộ tài liệu không được coi là quyết định đã thống nhất. Mâu thuẫn nghiệp vụ phải đối chiếu code và hỏi chủ dự án.

## Thứ tự nguồn chuẩn
Yêu cầu hiện tại và quyết định trực tiếp của chủ dự án → quy tắc repo áp dụng → quyết định có bằng chứng trong UI_APPROVAL → đặc tả chuẩn hóa của gói → ví dụ lịch sử. Khi hai yêu cầu nghiệp vụ vẫn xung đột, dừng phần phụ thuộc và hỏi; không tự sửa Server để khớp mockup.

Gói chỉ chứa tài liệu. Chưa tạo, build hoặc chạy CMSAlarmNext.Client. Kiểm gói đạt không đồng nghĩa ứng dụng đạt kiểm thử. Source Server và Client cũ có sẵn trong Solution, không chép vào ZIP.
