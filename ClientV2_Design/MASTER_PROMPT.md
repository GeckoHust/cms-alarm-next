# Lệnh giao Codex — CMSAlarmNext.Client mới

Bạn được giao chuẩn bị và triển khai Client mới theo bộ ClientV2_Design, từng phạm vi được duyệt.

## 1. Đọc và khảo sát trước khi code
Đọc AGENTS.md, CLAUDE.md tại repo, tài liệu được chúng tham chiếu, tiendotrienkhai.md và toàn bộ ClientV2_Design. Đọc UI_APPROVAL và UI_REFERENCE/MISSING_IMAGES trước khi dùng cụm từ “đã duyệt”. Hiện chỉ phong cách Hybrid được duyệt; 18 màn hình đang chờ.

Kiểm git status; không ghi đè việc đang dở. Khảo sát solution, SDK, quản lý package, Client.Sdk và Client cũ chỉ đọc. Lập bảng API thực có bằng chứng đường dẫn/DTO/quyền; không coi hợp đồng tạm là endpoint đã chạy. Đọc source liên quan có chọn lọc; không đọc secret, cấu hình production hoặc khóa bản quyền.

Đầu ra khảo sát: CURRENT_SYSTEM_REVIEW.md, TECHNOLOGY_SELECTION.md, API_GAP_ANALYSIS.md, phiếu triển khai có danh sách tệp, tiêu chí, lệnh kiểm và người review. Đặt tài liệu tiến độ mới trong thư mục tài liệu ClientV2 theo phiếu. Trình bày phương án rồi chờ chủ dự án duyệt trước khi sửa code. Yêu cầu đóng gói tài liệu không tự cấp quyền triển khai toàn bộ ứng dụng.

## 2. Phạm vi kỹ thuật
Tên project thực thi: CMSAlarmNext.Client. C# .NET 10; ưu tiên WPF + MVVM, DI, async/await, CancellationToken, log có cấu trúc, state dùng chung. ViewModel thuần không phụ thuộc WPF. Giải thích lựa chọn trước khi code; không tự đổi framework hoặc thêm thư viện thương mại.

Project mới độc lập tại đường dẫn mới được duyệt, dự kiến src/Clients/CMSAlarmNext.Client/. Giữ nguyên CmsAlarmNext.Desktop, Desktop.Presentation, Client.Sdk/Fake đang có, Server, Database, API Contract và driver. Chỉ tham chiếu SDK cũ nếu không cần sửa nó và đã kiểm ranh giới phụ thuộc. API thiếu ghi gap; Real Mode báo Unsupported, không trả fake.

## 3. Giao diện
Hybrid Navigation + Multi-Workspace + Modern Enterprise Security UI theo UI_UX_MASTER_DESIGN và DESIGN_SYSTEM. Dark mặc định, Light và VI/EN. Không tự thay phong cách; không coi hình AI hoặc ảnh Client cũ là screenshot Client mới.

Dựng Design System, component dùng chung, Mock Service, Login, Main Shell, Home Launcher, Dashboard. Hiển thị DEMO MODE, không có kết nối nền tới Server/thiết bị. Mock nhất quán giữa KPI, hàng đợi, cây, thẻ và bản đồ. Dùng state và interface; không nhúng dữ liệu mẫu vào View.

## 4. Bất biến nghiệp vụ
Unknown không phải 0/Offline/Disarmed; trạng thái kết nối, bảo vệ, báo động và xử lý tách riêng. Quyền/phạm vi rỗng fail-closed. Không đăng xuất chỉ vì 401/403 chưa xác minh. Tắt âm thanh, đọc thông báo hoặc đóng popup không tiếp nhận/đóng vụ.

Hợp đồng hiện kiểm được: IncidentState = New/Acknowledged/Closed; Priority 0–4 với 4 cao nhất. Không đảo ưu tiên, không tự thêm In Progress/Resolved vào API. Dashboard chỉ điều hướng xử lý; lệnh cần quyền, xác nhận, kết quả Server và đối soát khi Unknown.

## 5. Kiểm chứng và bàn giao từng đợt
- Build thành công, chạy unit test nghiệp vụ/ViewModel và kiểm localization. Xác minh lệnh tồn tại; build.ps1 hiện chưa có ở repo lúc đóng gói.
- Mock không cần Server/DB, không phát SMS/email/MQTT hay điều khiển thiết bị.
- Chụp cửa sổ ứng dụng thực tế 1920×1080 cho Dark/Light; kiểm VI/EN, 1366×768, 2K/4K và DPI theo roadmap. Không chụp toàn desktop của người dùng.
- Ghi lệnh, kết quả, ảnh, phần chưa kiểm, diff và API gaps. Review theo quy trình repo.
- Sau Login + Main Shell + Home Launcher + Dashboard: DỪNG để chủ dự án xem và duyệt. Không triển khai tiếp module chỉ vì mock đã chạy.
- Mỗi màn hình sau đó đi qua đề xuất → mock chạy được → screenshot → kiểm thử → chủ dự án duyệt; Real integration cần phạm vi riêng.

Không commit/push/merge, không xóa file, không đổi cấu hình production. Nếu thiếu ảnh vẫn có thể đề xuất prototype bằng đặc tả chữ sau khi được duyệt phạm vi; không tuyên bố khớp pixel với ảnh chưa có. Báo rõ điểm chờ quyết định.
