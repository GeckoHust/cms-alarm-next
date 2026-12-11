# UI/UX Master Design — CMSAlarmNext.Client
Phiên bản 1.0. 18 màn hình chính, chi tiết UI chờ duyệt. Các thông số layout/token lấy từ DESIGN_SYSTEM; không tự coi mô tả này là ảnh đã duyệt.

## 1. Vai trò, mục tiêu và điều hướng
Operator ưu tiên Monitoring/Alarm Center; Supervisor ưu tiên Dashboard/Reports; Technician ưu tiên Devices/Health; Administrator dùng quản trị. Đây là profile trải nghiệm đề xuất, không phải tên role/quyền Server đã xác minh. Chỉ mở trang mặc định trong phạm vi thực sự được cấp quyền; nếu không có quyền, hiện Empty Access, không mở toàn hệ thống.

Sidebar gồm:
- Workspace: Trang chủ, Dashboard.
- Vận hành: Giám sát trực tiếp, Trung tâm báo động, Bản đồ.
- Quản lý: Tổ chức & Trạm, Thiết bị, Liên động & Lịch.
- Phân tích: Lịch sử sự kiện, Thống kê & Báo cáo.
- Hệ thống: Sức khỏe hệ thống, Người dùng & Phân quyền, Cài đặt.

Home là launcher, Dashboard là tổng quan, Monitoring là giám sát thực thể, Alarm Center là xử lý vụ. Không tạo bốn hàng đợi độc lập. Notification Center nằm trong Shell; popup là cửa sổ do một manager quản lý.

## 2. Quy tắc xuyên suốt
Mọi màn dữ liệu có Loading, Empty, Error, Stale, NoPermission, Unsupported và DEMO. Empty chỉ có nghĩa truy vấn thành công và không có dòng; lỗi/không hỗ trợ không được hiển thị 0.

Scope gồm toàn bộ phạm vi được cấp quyền hoặc tập ID cụ thể. Tập rỗng = không dữ liệu; null/không xác định = chưa được truy cập. Khi đổi scope, hủy query cũ, đánh dấu loading; không ghép KPI scope mới với danh sách scope cũ. Phạm vi áp dụng cho cả drill-down; không tự mở rộng vì tài nguyên không tìm thấy.

Chọn một snapshot revision cho KPI/list/map liên quan. Thời gian hiện tại và lịch sử có nhãn riêng; khoảng thống kê không làm biến đổi “đang mở”. Mất kết nối giữ last-known kèm timestamp, khóa lệnh điều khiển; không giả số realtime.

Workspace key = module + entity ID + loại view; mở trùng thì focus. Filter và scroll giữ theo workspace. Đóng tab giải phóng subscription riêng; global alarm feed sống theo session. Khôi phục workspace chỉ khôi phục bố cục, ID và filter đã kiểm quyền; không phục hồi phiên xác thực hay lệnh đang chạy.

## 3. Danh mục và đặc tả 18 màn hình

### UI-01 — Đăng nhập
- Người dùng: mọi tài khoản. Cửa sổ gồm logo/tên, server endpoint (port nếu cần), danh sách server gần đây, user/password, hiện/ẩn mật khẩu, nhớ tài khoản, kiểm tra kết nối, VI/EN, phiên bản.
- Luồng: chọn chế độ → kiểm tra định dạng → kết nối/xác thực → tải quyền → khởi tạo session → Shell. Mock dùng danh tính giả và nhãn DEMO, không thử mạng.
- Nhớ tài khoản chỉ nhớ username/server, không tự lưu plaintext password/token. Không log nội dung password.
- Trạng thái: chưa kết nối, đang kiểm tra, sai thông tin, không đủ quyền, endpoint không tới được, phiên hết hạn, lỗi không xác định. Tránh nhiều submit đồng thời; cho hủy.
- Chấp nhận: tab order đúng, password bị che, lỗi tại field, đổi theme/language không xóa endpoint vô cớ, auth lỗi không mở Shell có dữ liệu.

### UI-02 — Main Shell
- Header: logo/tên, global search theo quyền, notification, số vụ chưa nhận, mute, full screen, theme, ngôn ngữ, avatar/tên/vai trò/user menu.
- Sidebar + workspace tabs + content; PageHeader thuộc từng module. Status Bar: API, realtime, cập nhật cuối, latency khi đo được, phiên bản, giờ/múi giờ.
- Tabs: mở/focus/đóng/đóng khác/ghim/sắp xếp, giữ state; xác nhận khi mất form chưa lưu. Đa màn hình bổ sung sau khi vòng đời ổn định.
- Notification drawer bên phải có Tất cả/Báo động/Hệ thống; read/unread chỉ là trạng thái thông báo. Click vụ mở Alarm Center đúng ID, không thực thi lệnh.
- Startup: auth → quyền → tạo Shell → bootstrap state/subscribe theo hợp đồng thật → restore workspace → ready. Snapshot-only phải ghi rõ chưa realtime.
- Chấp nhận: một header/sidebar; badge còn thấy khi đổi trang; menu và command đều kiểm quyền; logout dọn session/windows/subscriptions.

### UI-03 — Home Launcher
- Module card có icon, tên, mô tả, nhóm; favorites và workspace gần đây.
- Các module: Dashboard, Monitoring, Alarm, Map, Organizations, Devices, Events, Reports, Automation, Administration.
- Chỉ hiển thị module được phép; gần đây bị thu hồi quyền phải bị loại bỏ.
- Không có KPI/bảng báo động sao chép Dashboard. Search launcher tìm chức năng; global search tìm thực thể.
- Chấp nhận: một click vào card mở/focus workspace, favorites lưu riêng tài khoản; empty access giải thích rõ.

### UI-04 — Dashboard
- Toolbar: phạm vi tổ chức/trạm; khoảng thống kê; refresh; full screen; tùy chọn layout.
- KPI định hướng V2: tổng trạm, thiết bị, cảm biến, vụ báo động đang mở, chưa xử lý, trạm ARM. “Chưa xử lý” dùng New và nhãn “Chưa tiếp nhận” cho đến khi business xác nhận khác.
- Quy tắc: tổng trạm theo unique SiteKey; device theo DeviceId; cảm biến theo ID đầu vào hợp lệ, không lấy số thiết bị làm số sensor. Open = Alarm và State khác Closed; New = Alarm và State New, là tập con của Open, không cộng hai KPI. ARM không rõ tách riêng. Nguồn không có sensor hiện Unsupported.
- Trung tâm: Map hoặc Station Grid; danh sách vụ đang mở; camera xác minh tùy có nguồn. Click KPI truyền filter, click site mở detail, click alarm mở Alarm Center. Dashboard không có ARM/Acknowledge/Close.
- Dưới: xu hướng 24h, trạng thái thiết bị, phân bố loại, top trạm. Thống kê server chưa có hiện lý do; không suy từ trang lịch sử gần nhất. Mock có nguồn tổng hợp tương ứng dataset.
- Bốn nhóm nội dung định hướng từ chat (Overview, Alarm Monitoring, Analytics, Health) được quy về Dashboard, Alarm Center, Reports, System Health; không triển khai thêm bốn module trùng. Nếu muốn subtab riêng cần duyệt.
- Thu hẹp: camera vào detail, ưu tiên KPI/vụ cần chú ý; không nhồi tất cả chart trên 1366×768.
- Chấp nhận: cùng scope/revision với Monitoring/Alarm Center, stale không hiện realtime, click không mất context. PA3 Client cũ chỉ là căn cứ nghiệp vụ, không phải UI V2 đã duyệt.

### UI-05 — Monitoring Center
- Trái: organization tree, search, filter. Chính: station grid/list/map toggle.
- Card: tên, tổ chức, Online/Offline/Degraded/Unknown, Armed/Disarmed/Unknown, device online/total, số sensor khi có, vụ đang mở, updated-at.
- Filter nhanh All/Alarm/Offline/Warning/Armed/Disarmed và Unknown; All giới hạn bởi quyền.
- Double-click/card action mở UI-06; không thực thi ARM bằng click card. Sort ngoại lệ trước là đề xuất, phải hiển thị nhãn sort.
- Chấp nhận: grid/list chung nguồn và selection; virtualization; Unknown không bị filter vào Disarmed.

### UI-06 — Chi tiết trạm
- Header tên trạm, breadcrumb, 4 nhóm trạng thái độc lập: kết nối, bảo vệ, tín hiệu báo động, xử lý vụ.
- Tab: Overview, Devices, Input/Output, Camera, Floor Plan, Active Alarms, Event History.
- Overview chứa thông tin, thiết bị cần chú ý, vụ liên quan. Devices/IO/history truyền scope trạm cố định.
- ARM/DISARM chỉ khi quyền và capability cho phép, có xác nhận gồm trạm đích; Pending không được gửi lại mù. Timeout → Unknown → đối soát trạng thái/version.
- Chấp nhận: đổi tab không đổi phạm vi trạm; thiếu camera/map hiện empty; nhiều cửa sổ cùng trạm không tạo feed mạng riêng.

### UI-07 — Alarm Center
- Màn ưu tiên xử lý. Trên: KPI theo Priority thực tế và New/Acknowledged/Closed trong khoảng đã ghi rõ.
- Toolbar: scope, priority, loại, trạng thái, khoảng thời gian, search, reset.
- Grid: thời gian, Priority, loại, tổ chức, trạm, thiết bị/nguồn, cảm biến/vị trí nếu có, trạng thái, người nhận, thời gian chờ, thao tác.
- Verification panel: camera/ảnh, map/floorplan, thiết bị, lịch sử; không có nguồn ghi rõ, không hiển thị video mẫu như thật.
- Detail/timeline và processing dialog: tiếp nhận, ghi chú, hoàn tất nếu API hỗ trợ. Phân công/đang xử lý/resolved chỉ là chức năng đề xuất; capability chưa có thì Unsupported.
- Hợp đồng đang đọc: New → Acknowledged → Closed; thao tác Return hay chuyển khác phải theo API thực, không suy từ tên enum. Chuỗi 5 bước trong tư vấn không thay hợp đồng Server.
- Sort: priority giảm dần (4 trước), chờ lâu trước, ID tie-break. Người dùng đang chọn dòng không bị cướp focus khi sự kiện mới tới.
- Chấp nhận: duplicate/version cũ không tăng số vụ; read/mute/popup close không đổi State; command xung đột version hiện trạng thái mới để đối soát.

### UI-08 — Alarm Popup
- Một Popup Manager cho session; queue ưu tiên, một popup hiển thị và số còn chờ.
- Thông tin: loại/mức, trạm, nguồn, thời gian, camera/ảnh nếu có; action nhận/mở Alarm Center/xem map.
- Popup không chiếm focus nhập liệu bất ngờ; cấu hình hành vi âm thanh/popup qua UI-18. Không tạo 100 cửa sổ khi có burst.
- Close popup chỉ dismiss hiển thị. Mute có chỉ báo rõ, không cập nhật vụ. Tiếp nhận dùng cùng service/permission/version như UI-07.
- Chấp nhận: burst test, không rò window, queue ổn định, logout đóng popup; không phát âm thanh thật khi test nếu chưa được phép.

### UI-09 — Map Center
- GIS/Floor Plan switch, organization/map tree, filter trạng thái, search, zoom/pan, cluster, full screen, legend.
- Marker trạm/sensor/camera theo semantic; alarm pulse tiết chế, không đổi viewport của người đang thao tác nếu chưa chọn follow.
- Marker click mở panel và drill-down UI-06/UI-07; Floor Plan có breadcrumb.
- Map Editor là chức năng con cần quyền/capability riêng, save revision và xác nhận thay đổi; chưa có API thì mock, không sửa DB.
- Offline map: khảo sát license, nguồn tile và cache được phép; không tự tải hàng loạt. Mock dùng sơ đồ nội bộ không network.
- Chấp nhận: missing tile/coordinate là trạng thái riêng; Unknown marker không biến mất; disconnected có last-update.

### UI-10 — Tổ chức & Trạm
- Cây hành chính trái, danh sách giữa, property panel phải; toolbar tìm/thêm/sửa/xóa theo quyền.
- Organization → suborganization → station là mô hình đề xuất, chưa xác nhận Server hỗ trợ nhiều cấp. Giữ tách với cây kỹ thuật.
- Form trạm: chỉ trường đã khảo sát contract; validation và tác động quyền trước save. Xóa cần hiển thị dependencies và xác nhận; không giả thành công.
- Không tự tạo schema để hỗ trợ cây mong muốn; gap phải được ghi.
- Chấp nhận: cây/list cùng selection; quyền scope áp cho đọc/lệnh; form dirty được hỏi khi rời.

### UI-11 — Quản lý thiết bị
- Cây kỹ thuật Station → Line → Device → Input/Output là định hướng, Line cần kiểm contract.
- KPI/toolbar/DataGrid/detail; cột ID/tên/trạm/model/protocol/address/link/updated-at; cấu hình phụ thuộc loại/giao thức.
- Chức năng: thêm/sửa/xóa, diagnostics, kiểm kết nối, camera management, lịch sử, IO; chỉ qua service phù hợp.
- Test connection trong Mock chỉ mô phỏng. Client không Modbus/SDK driver trực tiếp.
- Chấp nhận: Device và IO đếm riêng; password thiết bị không lộ trong grid/log; thiếu capability vô hiệu hóa có lý do.

### UI-12 — Input/Output
- Grid/table; filter theo trạm/thiết bị/loại, Normal/Alarm/Unknown, enabled, ARM nếu contract có.
- Dòng: tên/địa chỉ/parent/device/link/signal/enabled/protection/output value/changed-at.
- ON/OFF output tách khỏi Alarm/Normal của input. Control cần quyền, xác nhận đích/giá trị, timeout và đối soát.
- IO configuration là dialog con, không viết dữ liệu thật trong giai đoạn mock.
- Chấp nhận: Unknown không hiển thị OFF; không gửi double-click thành hai lệnh; stale khóa control.

### UI-13 — Lịch sử sự kiện
- Filter: thời gian, scope, trạm, device, sensor, loại, priority, trạng thái, người xử lý; search/sort/paging/export.
- Grid page có tổng dòng nếu nguồn cung cấp, timestamp timezone rõ; detail timeline/read-only.
- Query mới hủy query cũ; lọc/sort/paging ở service/Server. Không tải một triệu dòng để dựng grid.
- Export snapshot query và scope, có progress/cancel; xin chọn file khi thực hiện, không tự xuất dữ liệu thật trong test.
- Chấp nhận: filter qua drill-down được giữ, phân trang ổn định, dữ liệu lỗi khác empty, export quyền đúng.

### UI-14 — Thống kê & Báo cáo
- Thanh scope/date/bucket/type, tổng quan và xu hướng là vùng chính; thanh ngang top trạm/device, phân bố mức/loại và hiệu quả xử lý.
- Báo cáo: alarm overview, theo giờ/ngày/tuần/tháng, nhận/đóng trung bình, tỷ lệ xử lý, kết nối/offline.
- Mỗi chỉ số có định nghĩa tử/mẫu, cửa sổ thời gian, timezone và nguồn. Mean response chỉ các vụ có mốc hợp lệ; không chia cho mọi event.
- Drill-down phải giữ điều kiện thống kê; export Excel/định dạng khác qua service, thư viện theo license được duyệt.
- Chấp nhận: không lấy RecentEvents làm toàn lịch sử; giờ tương lai/thiếu dữ liệu là gap; Unsupported không vẽ chart toàn 0.

### UI-15 — Liên động & Lịch
- Danh sách rule + editor Trigger → Condition → Action; schedule, ARM/DISARM, IO, notification, camera linkage.
- Danh mục trigger/action dựa capability; validation không cho rule thiếu nhánh; hiển thị timezone lịch.
- Mock chỉ mô phỏng trong bộ nhớ, không chạy worker thực hoặc gửi thông báo ra ngoài.
- Chấp nhận: không lưu rule mà Server chưa hỗ trợ; bật/tắt có quyền và audit khi tích hợp; cảnh báo form chưa lưu.

### UI-16 — Sức khỏe hệ thống
- Filter Server/site, status summary, resource chart/table và incident history.
- CPU/RAM/Disk/DB/API/realtime/MQTT/SMS/notification/uptime/client count chỉ khi Server có dữ liệu.
- Nhãn nguồn “Client”/“Server” rõ; không lấy CPU máy client thay CPU Server.
- Chấp nhận: last-updated theo nguồn, unavailable service khác unhealthy, health error không tự logout.

### UI-17 — Người dùng & Phân quyền
- User list/detail, role list, permission matrix, organization/station scope, profile, change password và audit.
- UI theo quyền; command kiểm lại trước gửi; Server là nguồn thực thi quyền cuối cùng.
- Permission matrix phân biệt Allow/Deny/Inherited nếu contract hỗ trợ; chưa có cơ chế kế thừa không tự thêm logic.
- Quyền/scope tải lỗi hoặc rỗng deny; thu hồi quyền đóng/che workspace và xóa state không còn quyền xem.
- Chấp nhận: không mở rộng quyền khi tree rỗng; password không log/lưu; auth failure phân biệt expired và forbidden.

### UI-18 — Cài đặt
- Nhóm General, Server Connection, Appearance, Language, Alarm Sound, Alarm Popup, Notification, Workspace, Map, Security, License, About.
- Phân biệt tùy chọn cá nhân V2 với cấu hình server. Phase đầu chỉ lưu local preference không nhạy cảm; thay server/session không tự bật kết nối thật.
- License chỉ đọc thông tin được phép; không đọc/đóng gói key. Các tác vụ server settings unsupported nếu thiếu API.
- Apply/Cancel/reset có phạm vi rõ; theme có preview, language không mất dirty state.
- Chấp nhận: preference V2 không ghi đè Client cũ; restore layout không ra ngoài màn hình; phiên bản lấy build metadata.

## 4. Quy hoạch 37 chức năng con
Tên trong chat dùng Form; triển khai WPF bằng Window/UserControl/ViewModel theo vai trò, không tạo 37 cửa sổ độc lập.

| Mục quy hoạch | Màn cha |
|---|---|
| LoginForm | UI-01 |
| MainForm; NotificationCenter | UI-02 |
| HomeForm | UI-03 |
| SystemOverviewForm | UI-04 |
| StationMonitoringForm; DeviceMonitoringForm | UI-05 |
| StationDetailForm | UI-06 |
| AlarmCenterForm; AlarmDetailForm; AlarmProcessingDialog | UI-07 |
| AlarmPopupForm | UI-08 |
| GISMapForm; FloorPlanForm; MapEditorForm | UI-09 |
| OrganizationManagementForm; StationManagementForm; LineManagementForm | UI-10 |
| DeviceManagementForm; DeviceConfigurationDialog; CameraManagementForm | UI-11 |
| InputOutputMonitoringForm; InputOutputConfigDialog | UI-12 |
| EventHistoryForm | UI-13 |
| AlarmAnalyticsForm; StatisticalReportForm; ReportExportDialog | UI-14 |
| AutomationRuleForm; ScheduleManagementForm; NotificationRuleForm | UI-15 |
| SystemHealthForm | UI-16 |
| UserManagementForm; RoleManagementForm; AuditLogForm | UI-17 |
| SystemSettingsForm; LicenseManagementForm; AboutForm | UI-18 |

## 5. Luồng nghiệm thu liên màn hình
1. Login Mock → Shell/DEMO → Home → Dashboard; đổi theme/ngôn ngữ vẫn giữ scope.
2. KPI New → Alarm Center với đúng filter; chọn vụ → site detail/map; số vụ không nhân đôi.
3. Mô phỏng mất kết nối → stale timestamp → lệnh khóa → phục hồi snapshot, giữ selection và không replay lệnh không rõ.
4. Role bị thu hồi scope → menu/workspace/data cùng thu hẹp; empty không thành All.
5. Popup burst → một manager → dismiss không đổi State; nhận vụ cập nhật các view cùng revision.
6. Event History/Reports cùng query scope/time; Unsupported không ngụy tạo kết quả.
7. Logout → đóng toàn cửa sổ/timer/feed/media → login tài khoản khác không thấy state cũ.

Các luồng 2–7 triển khai theo giai đoạn được giao; không vì có trong đặc tả mà vượt điểm dừng bốn màn đầu.
