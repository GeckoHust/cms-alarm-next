# Kế hoạch triển khai CMSAlarmNext.Client — trình duyệt
Ngày 2026-12-10 · Trạng thái: **CHỜ CHỦ DỰ ÁN DUYỆT, CHƯA CODE**.
Người lập/triển khai dự kiến: Codex. Review độc lập dự kiến: Claude, sau đó chủ dự án nghiệm thu UI.

## 1. Đề xuất phê duyệt
Triển khai **P1: Client mới chạy Mock độc lập**, gồm Login, Main Shell Hybrid, Home Launcher và Dashboard. Dùng C# .NET 10/WPF native + MVVM + DI; 3 project source + 3 project test mới, thêm vào Solution hiện tại; không đổi package chung. Dừng sau bốn màn cho chủ dự án duyệt, không tự làm các module còn lại.

Đây là phương án triển khai để duyệt, không thay quyết định UI_APPROVAL: 18 màn vẫn Pending; ảnh Hybrid gốc chưa có. Đề xuất dùng đặc tả chữ/token làm baseline prototype và trình screenshot thực để duyệt.

## 2. Kết quả khảo sát chi phối phương án
- SDK 10.0.401 có trên máy, khớp global.json. Solution có 21 project; chưa có CMSAlarmNext.Client.
- Server code thực tế WinForms, chưa thấy Client Gateway REST/SignalR; auth/monitor/maps ở client còn Fake/Unsupported. Không thể hứa tích hợp thật khi giữ Server nguyên trạng.
- Client cũ có WPF/MVVM nhưng điều hướng Login→Operator, không có khung Hybrid V2 cần thiết.
- Mock cũ có đường map/search ra nguồn ngoài; không bê composition root đó sang V2.
- Hệ thống đã bỏ Line; P1 chỉ dùng site/device/input, giữ Unknown, Priority 4 cao nhất và ba state hiện có.
- PA3/MED-01a đang sửa code cũ/package chung; P1 tránh toàn bộ những tệp đó.

Bằng chứng: [khảo sát](client-v2/CURRENT_SYSTEM_REVIEW.md), [lựa chọn công nghệ](client-v2/TECHNOLOGY_SELECTION.md), [API gaps](client-v2/API_GAP_ANALYSIS.md).

## 3. Kiến trúc đề xuất
~~~text
CMSAlarmNext.Client (WPF)
    ├── CMSAlarmNext.Client.Presentation (MVVM, state, contracts)
    └── CMSAlarmNext.Client.Services (Mock, persistence)
             └── Presentation
~~~
Không project mới nào tham chiếu Desktop cũ/Server/Infrastructure/DeviceGateway. P1 chưa tham chiếu SDK tạm; model UI nội bộ giữ ngữ nghĩa đã kiểm, adapter thật bổ sung sau.

Vòng đời: app giữ theme/localization/preferences; session giữ quyền, MonitorStore và WorkspaceManager; workspace giữ filter/selection/cancellation. Logout hủy session và bỏ state cũ. Một MockWorld sinh từ seed + clock; mọi KPI/list/notification đọc cùng revision. Query cũ sau đổi scope/logout bị bỏ.

## 4. Phạm vi P1 cụ thể
| Màn | Làm trong P1 | Để sau |
|---|---|---|
| UI-01 Login | Form endpoint/user/password, demo profile, giả lập thành công/sai thông tin/offline, hủy, VI/EN | Auth/token/health HTTP thật |
| UI-02 Shell | Header, sidebar 230/56, workspace tabs, status, DEMO, notification drawer cơ bản, theme/locale/fullscreen | Detach tab sang màn khác, popup alarm đầy đủ |
| UI-03 Home | Module cards theo capability mock, favorites/recent | Nội dung module quản trị |
| UI-04 Dashboard | 6 KPI, site grid, danh sách vụ, camera placeholder, chart giả cùng nguồn, scope/time/refresh, stale/empty/error | GIS tile, media native, xử lý lệnh/vụ, API thật |

Workspace P1: mở/focus chống trùng, đóng/đóng khác, ghim, đổi thứ tự bằng menu trái/phải, giữ filter/selection. Lưu layout theo demo account và kiểm quyền khi restore. Chưa drag-and-drop/detach.
Drill-down tới module chưa triển khai mở trang “Chưa triển khai” có tên đích + filter/ID đã truyền, không giả đã hoàn thành chức năng đó.
Scope P1 chọn site trong tập được mock cấp quyền; không dựng cây Organization nhiều cấp hay Line. Tên UI “Phạm vi trạm”; thiết kế quản lý sẽ duyệt riêng.
Camera panel ẩn/hiện được, hiện “Chưa tích hợp camera”; map dùng Station Grid. Không tải ảnh/tile/video bên ngoài.

KPI: unique site/device/input, Alarm mở theo State != Closed, chưa tiếp nhận theo State == New, số site Armed; Unknown riêng. New là tập con của open, không cộng hai nhóm. Chọn khoảng thời gian chỉ ảnh hưởng stats lịch sử, không đổi KPI trạng thái hiện tại.
Mock stats sinh từ cùng lịch sử, không random độc lập mỗi card. Profile Unsupported sensor/stats hiện “—” và lý do.

## 5. Các bước nhỏ và điểm kiểm
| Bước | Đầu ra | Kiểm chính |
|---|---|---|
| V2-01a | 6 project, reference, bootstrap Mock-only | Build/test scaffold, architecture guard |
| V2-01b | Tokens Dark/Light, resx VI/EN, component nền, MockWorld/state | Locale keys, Unknown/scope/count, deterministic seed |
| V2-01c | Login + Shell + Home, workspace/preferences | Session cancel, chống trùng tab, restore quyền, không network |
| V2-01d | Dashboard + scenario selector + preview harness | KPI cùng scope/revision, stale/Unsupported, layout |
| V2-01e | Test, screenshot, báo cáo, review | Build 0 warning, kiểm UI và giới hạn; dừng chủ dự án |

Một phiếu P1 chứa giới hạn chung; không tự mở rộng ra P2. Nếu UI foundation cần thay kiến trúc/package, báo phương án bổ sung.

## 6. Phạm vi tệp
Định nghĩa chi tiết trong [phiếu V2-01](tasks/2026-12-10-client-v2-p1.md).
- Tạo mới 3 thư mục src/Clients/CMSAlarmNext.Client*, 3 thư mục tests/CMSAlarmNext.Client*.Tests.
- Tệp nguồn đang có duy nhất dự kiến sửa: CmsAlarmNext.sln để thêm 6 project và cấu hình tương ứng. Không đổi startup project Client cũ.
- Tiến độ: tiendotrienkhai.md chỉ thêm/cập nhật khối V2-01, bảo toàn khối của người khác.
- Kết quả/ảnh/docs theo phạm vi phiếu. Không sửa ClientV2_Design hoặc ZIP đã phát hành trong đợt code P1.
- Không sửa Directory.Build.props/Directory.Packages.props/global.json. Không Server/DB/API/SDK cũ/driver/Client cũ.

## 7. Kiểm thử và nghiệm thu
1. Build executable mới và 3 test project với artifacts riêng; không build/chạy toàn Solution có test DB.
2. Tests bắt buộc: unique count, Priority order, scope rỗng, Unknown, stale giữ timestamp, query mới thắng response cũ, logout không nhận update cũ, workspace key/close/restore, mock consistency.
3. Architecture guard: Presentation không WPF; Client không Server/DB/driver/old Desktop. Composition Mock không có network backend; không tile/search/probe network.
4. Resx VI/EN đủ khóa; theme toàn app; WPF tests STA render/smoke, test không kích hoạt hardware/audio.
5. Screenshot bốn màn × Dark/Light × VI/EN = 16 ảnh 1920×1080, ghi DPI/seed/revision. Render harness không thay kiểm thao tác thật.
6. Kiểm 1366×768 và 1920×1080; layout render 2560×1440/3840×2160; DPI 100/125/150/200% và hai màn hình ghi đúng phần thực kiểm được. Thiếu thiết bị thì ghi pending.
7. Đóng/mở tab, logout/relogin; log/preference chỉ trong .run/client-v2 khi dev. Không rò dữ liệu giữa demo account.
8. Claude review độc lập theo docs/reviews/README, xử lý nhận xét theo quy trình; chủ dự án duyệt screenshot/chạy app.

Không có cam kết thời gian/hiệu năng sản phẩm khi chưa đo. Tải 1k/10k/100k/1m và soak thuộc pha tối ưu sau; P1 tập trung correctness và khung UI.

## 8. Pha tiếp theo — chưa xin triển khai trong phiếu P1
P2: Monitoring/Station/Alarm/Popup; P3: quản lý thiết bị/IO/users; P4: Map/history/reports/automation/health/settings; P5: tích hợp API nếu có; P6: hiệu năng/đa màn/đóng gói. Mỗi pha có phiếu riêng, duyệt UI từng màn. Bất kỳ thay đổi Server cần kế hoạch riêng; không nằm trong lộ trình code Client được duyệt ở đây.

## 9. Các điểm xin duyệt cùng P1
| Mã | Đề xuất |
|---|---|
| D1 | 3 project source + 3 project test mới, WPF native/MVVM/DI; thêm vào CmsAlarmNext.sln |
| D2 | Mock-only P1, không SDK cũ/HTTP/GIS/video thật; không đổi package chung |
| D3 | Bốn màn theo đặc tả chữ vì thiếu ảnh; screenshot thực dùng để duyệt sau |
| D4 | Scope site, không Line/tổ chức nhiều cấp trong P1; Priority P0…P4 và 3 State giữ nguyên |
| D5 | Codex triển khai/tự kiểm, Claude review độc lập; dừng sau UI-01…04 |

Duyệt P1 không là duyệt toàn bộ 18 màn, tích hợp thật hoặc thay đổi Server. Người dùng có thể trả lời “Duyệt D1–D5, triển khai V2-01” hoặc nêu mục cần đổi.

## 10. Kết quả khảo sát hiện tại
Chỉ tạo tài liệu kế hoạch/khảo sát/phiếu chờ giao. Chưa tạo project, sửa solution, chạy build/test hoặc mở ứng dụng. Không commit/push; giữ nguyên các thay đổi có sẵn.
