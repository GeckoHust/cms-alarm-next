# Báo cáo kiểm tính nhất quán
Ngày: 2026-12-10. Phạm vi: bộ tài liệu bàn giao, không phải review mã nguồn Client V2.

## 1. Đối chiếu nội dung
| Chủ đề | Khác biệt/nguồn | Cách thống nhất |
|---|---|---|
| Project | Client cũ tên CmsAlarmNext.Desktop | Project mới CMSAlarmNext.Client, đường mới; không thay Desktop |
| Framework | Chat sớm có ví dụ MainForm.cs | WPF Window/UserControl, .NET 10 + MVVM ưu tiên theo yêu cầu mới/ADR |
| Hybrid | Sidebar hoặc Launcher từng là phương án | Hybrid gồm cả hai + workspace, người dùng đã chọn |
| Kích thước | Sơ bộ 52/220/36/28; prompt sau 56/230/40/30 | Dùng bộ prompt sau làm baseline DESIGN_SYSTEM, vẫn chờ duyệt chi tiết |
| Theme | Dark có palette, Light chưa có | Dark giữ nguồn; Light ghi rõ đề xuất mới |
| Phê duyệt | Trợ lý từng nói “hình đã duyệt” | Chỉ công nhận câu duyệt phong cách của người dùng |
| Workflow | Tư vấn 5 bước; SDK thực 3 state | Bám New/Acknowledged/Closed, ghi gap không sửa Server |
| Priority | Chat 4 nhãn; SDK 5 giá trị | Giữ 0–4, 4 cao nhất, chờ mapping nhãn |
| Dashboard | V2 khác PA3 trên client cũ | Tách phạm vi; không chuyển phê duyệt PA3 sang V2 |
| Dashboard 4 nhóm | Có nguy cơ nhân đôi chức năng | Quy về Overview/Alarm Center/Reports/Health |
| Empty vs Unknown | Nguồn API có thể thiếu | Nullable/availability và timestamp; không tạo số 0 |
| Mock vs Real | Muốn UI chạy độc lập | Mock mặc định prototype; không fallback fake trong Real |
| Phase đầu | Prompt Foundation chưa có Dashboard | P1 gồm UI-01…04 và dừng, theo bàn giao cuối |
| 18 vs 37 | Màn chính và chức năng con khác số lượng | 18 ID cố định, 37 mục map về màn cha |
| AGENTS | Giải nén có thể ghi đè quy tắc gốc | ZIP có root ClientV2_Design, AGENTS chỉ ở trong gói |
| Build | CLAUDE nhắc build.ps1 | Đã kiểm tệp không tồn tại; lệnh mẫu dotnet chỉ dùng khi project có |
| Images | Lịch sử có lượt yêu cầu tạo lại ảnh | 0 binary ảnh gốc, có manifest thiếu, không placeholder giả |

## 2. Kiểm gói
Bằng chứng kiểm cơ học ghi trong VALIDATION.json ở cùng thư mục: đủ tám tệp bắt buộc, ID 18 màn, 37 chức năng, liên kết nội bộ, CRLF/UTF-8, SHA-256, nội dung ZIP khớp byte và giải nén đọc lại được. Kiểm này không đánh giá hình vì chưa có binary ảnh.

Đối chiếu thủ công: ranh giới Server/DB/Client cũ, trạng thái duyệt, token, workflow, Priority, mock isolation, điểm dừng và các gap thống nhất giữa prompt/UI/architecture/roadmap/approval.

## 3. Giới hạn
- Không có ảnh Hybrid để so khớp thị giác; không đánh dấu duyệt màn.
- Chưa triển khai project mới nên không chạy build/test/UI, contrast, DPI, đa màn hình hoặc đo hiệu năng.
- Chưa kiểm đủ toàn bộ API; P0/P5 phải khảo sát bằng source thật.
- Lịch sử prompt dài bị giới hạn 20.000 ký tự; không tuyên bố toàn bộ nguyên văn đã khôi phục.
- Bộ đặc tả sẵn sàng cho khảo sát/lập phiếu và prototype được duyệt, chưa đủ bằng chứng để bỏ cổng duyệt hoặc tích hợp thật.

Không sửa bất kỳ source/config hiện hữu, không commit/push, không thao tác DB/thiết bị trong việc đóng gói.
