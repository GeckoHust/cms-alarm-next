# Căn cứ và giới hạn truy xuất

## Nguồn hội thoại
Chat “Tư vấn Dashboard Codex”, ID 6b1a4e26-4e90-83ec-9be9-1dbabc8be751, truy xuất 2 trang đến hết lịch sử mà công cụ trả về ngày 2026-12-10.
- Người dùng: “tôi duyệt theo phong cách hybrid, thiết kế chi tiết từng giao diện để tôi duyệt” (turn 09e8957d-9fb8-4fa4-b9c4-df065fec2174). Chỉ xác nhận phong cách; không xác nhận 18 màn hình.
- Yêu cầu project mới và prompt tổng thể (turn 4a24fae2-e98a-4dc0-9b7a-1a488c510349): tên project, C# .NET 10, WPF/MVVM ưu tiên, 18 màn hình, theme, mock, tách Server. Phần trả lời dài bị công cụ giới hạn ở 20.000 ký tự; phần cuối danh sách quản lý tài liệu không truy xuất đủ. Không khẳng định phục hồi nguyên văn toàn bộ.
- Thiết kế Main Shell (turn aa11949c-0269-420e-abe4-beb570a8a5cb): Hybrid, phạm vi, workspace, notification, popup.
- Thiết kế tổng thể (turn c05d79ee-85f3-408b-8d38-65d228f6c2b5): 18 màn hình chính, 37 Form/Workspace/Dialog đề xuất.
- Bàn giao cho Codex (turn 56fd006b-df9f-4ee6-9af9-c4e129ac7d3f): thư mục ClientV2_Design, điểm dừng sau bốn màn đầu.
- Có yêu cầu ảnh Hybrid và tạo lại; có lời nhận ảnh sai trong lịch sử. Các lượt tạo ảnh không cung cấp binary/tệp ảnh qua công cụ đọc chat. Không thể xác minh ảnh cuối đúng hay đã duyệt.
- Ảnh Defense IA do người dùng đính kèm không có nội dung binary trong lịch sử; ảnh web/image_group không phải thiết kế Hybrid được duyệt và không được lấy thay thế.

## Căn cứ repo đã đọc (chỉ đọc)
- CLAUDE.md: quy trình, .NET 10/WPF/MVVM, ranh giới API, CRLF, thư viện độc quyền, build tránh khóa bin.
- tiendotrienkhai.md: công việc đang dở; build.ps1 chưa có; tránh sửa chồng PA3/MED-01a.
- docs/README.md; docs/tasks/README.md; docs/adr/0005-client-wpf.md.
- docs/Ke-hoach-dashboard-client.md và docs/tasks/2026-12-10-dashboard-pa3.md: bối cảnh Client cũ, không chuyển phê duyệt PA3 sang V2.
- src/Clients/CmsAlarmNext.Client.Sdk/Contracts/MonitorContracts.cs: enum, Priority, SiteKey, snapshot.
- src/Clients/CmsAlarmNext.Client.Sdk/CmsAlarmNext.Client.Sdk.csproj: hợp đồng tạm, net10.0.
- global.json: SDK 10.0.401, latestPatch. Tệp có thể thay đổi sau ngày đóng gói.

Không kiểm kê toàn bộ endpoint Server trong việc đóng gói; roadmap yêu cầu khảo sát trước tích hợp. Không đọc secret hoặc dữ liệu thật.

## Phân loại nội dung
1. Yêu cầu bắt buộc: project mới, phạm vi bảo toàn, Hybrid, .NET 10, theme, mock, kiểm duyệt.
2. Định hướng từ chat: cấu trúc 18 màn, 37 chức năng, palette Dark và kích thước prompt cuối.
3. Chuẩn hóa/đề xuất trong bộ bàn giao: palette Light, interface service, cây project, test case, chính sách workspace cụ thể, trường metadata dữ liệu. Cần duyệt trong phiếu; không gắn nhãn đã chốt.
4. Thiếu: binary ảnh Hybrid, duyệt chi tiết UI, ánh xạ toàn bộ API, quyết định các gap nghiệp vụ.

Bộ gói ưu tiên tính trung thực của nguồn thay vì suy đoán những phần không truy xuất được.
