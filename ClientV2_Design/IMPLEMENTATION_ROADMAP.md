# Lộ trình triển khai — Client V2
Phiên bản 1.0. Tất cả giai đoạn code cần phiếu đã duyệt. Gói thiết kế không phải lệnh tự chạy tất cả giai đoạn.

## 1. Cổng và phạm vi
| Giai đoạn | Đầu ra | Phụ thuộc / cổng dừng |
|---|---|---|
| P0 — Khảo sát | Review hệ thống, tech choice, API gaps, phiếu và phạm vi | Chờ chủ dự án duyệt phiếu trước code |
| P1 — Nền tảng + lát cắt đầu | Project mới, Design System, Mock, UI-01…UI-04 chạy được | DỪNG bắt buộc sau bốn màn để chủ dự án duyệt |
| P2 — Vận hành | UI-05/06/07/08 + Notification đầy đủ | Duyệt từng màn và luồng xử lý mock |
| P3 — Quản lý | UI-10/11/12/17 + dialog con | Duyệt scope/data model còn thiếu trước phần phụ thuộc |
| P4 — Nâng cao | UI-09/13/14/15/16/18 | API chưa có dùng Mock/Unsupported, không sửa Server |
| P5 — Tích hợp | Adapter Real theo API thực đã kiểm | Phê duyệt riêng endpoint/môi trường/lệnh; không thiết bị thật mặc định |
| P6 — Hoàn thiện | Hiệu năng, DPI, đa màn hình, soak, đóng gói client | Review, xử lý lỗi và nghiệm thu release |

P1 bổ sung Dashboard vào giai đoạn nền tảng để tuân điểm dừng bốn màn trong lời bàn giao cuối. Chức năng UI-18 Appearance/Language chỉ cần service/control nền trong P1; toàn trang Settings thuộc P4. Notification/Popup đầy đủ thuộc P2; P1 có vị trí và state mock cơ bản trong Shell.

## 2. P0 — Khảo sát có bằng chứng
- Đọc quy tắc, tiến độ và git status. Khoanh việc PA3/MED-01a đang dở, không sửa chồng.
- Kiểm SDK/tools thực tế; đọc csproj/props/solution; liệt kê project mới và phụ thuộc dự kiến.
- Lập CURRENT_SYSTEM_REVIEW, TECHNOLOGY_SELECTION, API_GAP_ANALYSIS và SCREEN_INVENTORY từ 18/37 danh mục.
- Quyết định ánh xạ Priority, trạng thái vụ, scope/organization, UI thiếu ảnh; tách phần độc lập có thể làm Mock.
- Phiếu ghi file được sửa, tiêu chí đo được, không được làm, test an toàn, người review. Không coi lời trợ lý “đã duyệt” là bằng chứng chủ dự án.

## 3. P1 — Lát cắt đầu có thể chạy
Thứ tự: project/tests → token/theme/localization → component nền → MockWorld/state → Login → Shell/navigation/workspace → Home → Dashboard.
- Đường build/restore và project references đúng, Presentation thuần.
- Launch Mock không cần Server, không socket/HTTP/driver.
- UI-01/02/03/04 đủ Dark/Light, VI/EN, DEMO, loading/empty/error/stale/Unsupported.
- Dashboard có KPI semantics và drill-down mock; module chưa làm hiển thị trang đích mô tả chưa triển khai, không nút “thành công” giả.
- Save/restore chỉ preference an toàn; kiểm đóng/logout.
- Screenshot thực tế bốn màn 1920×1080, Dark/Light; ghi DPI và locale.
- Build + test + review; dừng để chủ dự án xem. Không tự tiếp P2 kể cả test xanh.

## 4. P2–P4 — Theo từng màn
Mỗi phiếu: đọc nghiệp vụ thật → layout đề xuất → duyệt phạm vi prototype → triển khai Mock → test → screenshot → chủ dự án duyệt chi tiết. Không cần cùng lúc viết mọi dialog trong 37 mục.
P2 ưu tiên alarm lifecycle, queue/popup/dismiss/mute, không cướp focus, stale và phiên.
P3 ưu tiên permission/scope và phân biệt Device/IO, dirty form, command Unknown.
P4 ưu tiên phân trang lịch sử, aggregate đúng, map/media license, Unsupported health/automation.

## 5. P5 — Tích hợp có giới hạn
Làm auth/permission → query read-only → snapshot/realtime → reconcile → command đã được cho phép. Với mỗi service: contract evidence, mapping, capability, timeout/retry, test fake HTTP/realtime và kiểm môi trường dev đã duyệt.
Server/DB/API giữ nguyên. API thiếu thì dừng chức năng, ghi gap; không mở rộng backend trong phiếu Client. Không tự kết nối/điều khiển thiết bị thật hoặc gửi thông báo thật.

## 6. Ma trận kiểm thử
| Nhóm | Kịch bản / bằng chứng cần có |
|---|---|
| Build | project mới và test được duyệt; 0 lỗi, xử lý warning theo props |
| Nghiệp vụ | đếm unique, Alarm khác Fault, P4 cao nhất, New/ack/closed, Unknown |
| Quyền | deny/null/empty/scope revoked, filter query không mở rộng |
| Async | đổi scope liên tiếp, cancel, logout, out-of-order, stale, reconnect |
| Lệnh | success/fail/Unknown, chống gửi lặp, đối soát version |
| UI | 18 màn theo pha, Dark/Light, VI/EN, keyboard và label |
| Layout | 1366×768, 1920×1080, 2560×1440, 3840×2160; DPI 100/125/150/200% phù hợp thiết bị |
| Đa màn hình | di chuyển, detach khi triển khai, rút màn, restore vị trí |
| Lifecycle | mở/đóng workspace nhiều lần, logout đóng timer/feed/media |
| Tải | 1k site/10k device/100k IO/1m history với paging, đo tài nguyên |
| Isolation | Mock không network/DB/device, preference không đụng Client cũ |
| Vận hành dài | thời lượng soak được duyệt, ghi seed/máy/CPU/RAM/handles và biến động |

Không cần chạy mọi tổ hợp độ phân giải × DPI khi không khả thi; ghi rõ tổ hợp đã chạy và còn thiếu, không đánh dấu toàn bộ đạt. Kiểm screenshot và tương phản bằng UI thực; chưa có app không có kết quả build.

## 7. Lệnh mẫu sau khi project đã được tạo
Kiểm công cụ và project trước dùng; đây không phải kết quả đã chạy:
~~~powershell
dotnet --info
dotnet --list-sdks
dotnet build src/Clients/CMSAlarmNext.Client/CMSAlarmNext.Client.csproj --artifacts-path .run/client-v2-artifacts
dotnet test tests/CMSAlarmNext.Client.Presentation.Tests/CMSAlarmNext.Client.Presentation.Tests.csproj --artifacts-path .run/client-v2-artifacts
dotnet test tests/CMSAlarmNext.Client.Services.Tests/CMSAlarmNext.Client.Services.Tests.csproj --artifacts-path .run/client-v2-artifacts
~~~
Chạy UI tests an toàn theo hướng dẫn harness sau khi được tạo. build.ps1 chưa tồn tại tại lúc đóng gói: không gọi mù lệnh trong CLAUDE.md. Không kill Server đang chạy để lấy quyền ghi bin.

## 8. Hồ sơ từng lần bàn giao
Cập nhật phiếu Kết quả và tiến độ theo repo. Tài liệu phát sinh: PROJECT_OVERVIEW, CURRENT_SYSTEM_REVIEW, TECHNOLOGY_SELECTION, SCREEN_INVENTORY, UI_COMPONENT_LIBRARY, API_INTEGRATION, API_GAP_ANALYSIS, tiến độ và test report. Không sao chép nhiều bản design mâu thuẫn; dùng link tới nguồn chuẩn trong ClientV2_Design.

Screenshot: docs/ui-preview/client-v2/<revision>/<id>-<slug>-<theme>-<locale>.png. Ghi build/commit hoặc dirty-state, DPI, screen, mock seed, tester và known issues. Không dùng ảnh AI thay screenshot triển khai. Review độc lập theo quy tắc repo; không tự đóng mục chủ dự án chưa duyệt.
