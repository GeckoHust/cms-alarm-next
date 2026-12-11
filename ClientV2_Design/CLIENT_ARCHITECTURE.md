# Kiến trúc Client mới
Phiên bản 1.0. Thiết kế triển khai đề xuất, cần duyệt trong phiếu nền tảng. Không là quyết định thay kiến trúc Server.

## 1. Nền tảng và ranh giới
C# .NET 10; project UI net10.0-windows + UseWPF; MVVM + DI. Presentation thuần net10.0, không tham chiếu WPF. CommunityToolkit.Mvvm và DI là lựa chọn phù hợp ADR 0005 hiện có; kiểm package thực tế và license trước dùng. Không tự nâng SDK/package chung. global.json đang khóa 10.0.401/latestPatch; phải kiểm dotnet --info/--list-sdks trước build.

Client chỉ đi qua service/REST/realtime; không tham chiếu Server, Core nghiệp vụ Server, Infrastructure DB, DeviceGateway hoặc driver. Không truy cập PostgreSQL/SQL trực tiếp. Không đổi schema/API để khớp UI. Không tái sử dụng View/ViewModel của Desktop cũ làm nền project mới; chỉ nghiên cứu hành vi.

## 2. Cấu trúc đề xuất
Dùng project thực thi đúng tên CMSAlarmNext.Client; tên phân biệt với CmsAlarmNext.Client.Sdk hiện có. Các project phụ là phần đề xuất để kiểm ranh giới bằng build/test.

~~~text
src/Clients/
  CMSAlarmNext.Client/                 net10.0-windows, WPF composition root
    App.xaml(.cs)
    Shell/
    Modules/<Module>/Views/
    Shared/Controls/
    Shared/Dialogs/
    Shared/Themes/
    Shared/Icons/
    Resources/Strings.resx
    Resources/Strings.en-US.resx
    Services/                           adapter UI: dispatcher/dialog/window
  CMSAlarmNext.Client.Presentation/    net10.0
    Modules/<Module>/ViewModels/
    Contracts/
    Models/
    State/
    Navigation/
  CMSAlarmNext.Client.Services/        net10.0
    Mock/
    Api/
    Realtime/
    Settings/
tests/
  CMSAlarmNext.Client.Presentation.Tests/
  CMSAlarmNext.Client.Services.Tests/
  CMSAlarmNext.Client.Ui.Tests/
~~~

Module: Authentication, Home, Dashboard, Monitoring, AlarmCenter, MapCenter, Organizations, Devices, Events, Reports, Automation, SystemHealth, Administration, Settings. StationDetail thuộc Monitoring; IO thuộc Devices; Popup/Notification là service cấp session với view riêng.

Phụ thuộc: WPF → Presentation; WPF composition root → Services; Services → Presentation.Contracts. Tests → project tương ứng. Presentation không → Services/WPF. Services.Api có thể → SDK hiện tại chỉ đọc nếu kiểm tương thích. Không có project mới → Desktop cũ/Server/DB.

Solution entry, Directory.Packages.props và props chung không nằm trong quyền sửa mặc định của gói; liệt kê chính xác trong phiếu nếu cần. Không ghi đè AGENTS.md gốc khi giải nén.

## 3. Trách nhiệm và vòng đời
| Thành phần đề xuất | Trách nhiệm | Vòng đời |
|---|---|---|
| SessionService | user/auth/expiry/permission snapshot, logout | một phiên |
| PermissionService | can-view/can-execute, scope fail-closed | một phiên |
| NavigationService | route và kiểm quyền | một phiên |
| WorkspaceManager | registry key, focus/close/pin/restore | một phiên |
| MonitorStore | snapshot/revision/entities, trạng thái stale | một phiên |
| RealtimeCoordinator | một feed, bootstrap/reconnect/resync | một phiên |
| AlarmPopupManager | queue popup, mute/notification policy | một phiên |
| ThemeService/LocalizationService | resource, preference | ứng dụng |
| IUiDispatcher/IDialogService | marshal UI và dialog | adapter WPF |
| ViewModel | state tương tác của workspace | workspace |
| MediaSession | giới hạn decoder, cleanup | panel/window |

Không đặt nghiệp vụ vào MainWindow/MainViewModel. Code-behind chỉ wiring, focus, interop thực sự cần UI. Tác vụ dài nhận CancellationToken; không .Result/.Wait/Thread.Sleep trên UI. Dispose timer/subscription/media khi đóng và logout; command chạy muộn không được cập nhật session mới.

## 4. Service contract đề xuất (không phải Server API có sẵn)
| Interface | Hành vi |
|---|---|
| IAuthenticationService | SignIn, sign-out, session validation; không tự gia hạn phiên hết hạn |
| IPermissionService | quyền module/action và AllowedScope |
| IMonitorService | snapshot + changes với capability/version nếu nguồn có |
| IAlarmService | query/detail/acknowledge/close khi hỗ trợ |
| IStationService / IDeviceService / IIoService | query/detail và lệnh có capability |
| IOrganizationService | cây và danh mục, không giả hierarchy |
| IEventHistoryService / IReportService | query phân trang, aggregate, export |
| IMapService / IMediaService | metadata/map/media abstraction |
| IAutomationService / IAdministrationService | nghiệp vụ cấu hình khi có API |
| IHealthService | dữ liệu có nhãn nguồn, availability |
| IClientPreferencesStore | theme/language/workspace, không chứa password |

Kết quả query cần Data, Availability (Current/Stale/Unsupported/Error), UpdatedAt, Scope, Revision khi có và lỗi có mã. Empty là Data rỗng khi Current. Không thêm field vào DTO Server chỉ để đáp ứng interface Client; adapter ánh xạ và báo thiếu.

Kết quả command phân biệt Succeeded, Rejected/Failed, Unknown; có correlation ID và server version nếu contract có. Unknown cần query lại, không retry command vô hạn. GET retry hữu hạn với backoff/jitter; giới hạn timeout được cấu hình và kiểm qua test. Default cụ thể phải được duyệt theo API khảo sát.

## 5. Model và bất biến đã kiểm
MonitorContracts.cs hiện là hợp đồng tạm:
- SiteKey.Local = Guid.Empty; không hiểu Empty GUID là “không chọn site”.
- ArmState: Unknown/Armed/Disarmed.
- LinkHealth: Unknown/Online/Degraded/Offline.
- IncidentKind: Alarm/Fault.
- IncidentState: New/Acknowledged/Closed.
- Incident.Priority 0–4, 4 cao nhất; Incident.Version dùng chống ghi đè state cũ.
- MonitorSnapshot gồm Sites, Status, Devices, OpenIncidents, RecentEvents; không đủ để suy ra mọi sensor, organization hierarchy hoặc thống kê lịch sử.

Dùng ID để join và count unique; không dùng tên. Event khác Incident: một vụ có nhiều occurrences/events. Scope AllAuthorized khác SelectedIds rỗng; tập quyền chưa tải là Deny/Loading. Không dùng nullable filter với nghĩa “không lọc”.

Quy trình 5 bước trong chat là định hướng, chưa hỗ trợ theo contract đọc được. Không thêm enum InProgress/Resolved vào API. Ghi GAP-01 nếu cần triển khai chức năng đó.

## 6. Đồng bộ và tính nhất quán
1. Xác thực và nạp quyền; không có quyền không tải dữ liệu toàn cục.
2. Kiểm capability snapshot/feed/cursor. Nếu có sequence/watermark: subscribe/buffer → snapshot tại mốc → áp events sau mốc, dedup ID/version.
3. Nếu không có bảo đảm cursor/sequence, không hứa không mất sự kiện; ghi gap, polling/resnapshot có nhãn snapshot, không gọi “real-time” trên UI.
4. Áp batch vào state trên dispatcher qua projection; một revision cho các view liên quan. Update có Version cũ bị bỏ; gap/overflow → resync, không lặng lẽ bỏ alarm.
5. Reconnect backoff hữu hạn và jitter; sau phục hồi tải lại snapshot rồi reconcile. Lệnh Unknown được đối soát riêng, không tự replay.
6. Query scope mới có generation/cancellation để response cũ không thay data mới.
7. Logout hủy lifetime token; không cho continuation cũ ghi vào session mới.

Permission thay đổi phải lọc state, workspace và subscriptions. Không chỉ ẩn menu. API thật vẫn xác thực quyền server-side.

## 7. Mock Mode
Mặc định khởi động an toàn bằng Mock trong các bản prototype. Chế độ chọn tường minh; không fallback Real → Mock khi mất kết nối. Composition root Mock không đăng ký HTTP client hoạt động, SignalR connection hoặc driver; test xác nhận không phát network.

Dữ liệu seed và clock điều khiển được. Một MockWorld dùng chung entity ID, incidents, device/link/protection, history và stats. Query phân trang trên dataset/sinh lười; không cần một triệu object trong bộ nhớ. Không hard-code fake trong XAML/ViewModel.

Kịch bản cần có:
- Healthy; alarm burst; mixed P0–P4; Unknown ARM/link; Degraded; mất kết nối/stale; reconnect.
- Không quyền, quyền rỗng, quyền bị thu hồi; session hết hạn; forbidden nhưng phiên còn hợp lệ.
- Unsupported sensor/stats/media; empty hợp lệ; lỗi query.
- Command success/rejected/timeout Unknown; acknowledge đổi counters; restore signal không tự close vụ.
- Duplicate/out-of-order events; late response sau đổi scope/logout.
- Không camera, tên VI/EN dài, 0 trạm, quy mô lớn.

Mock lệnh chỉ đổi bộ nhớ, có audit giả ghi rõ DEMO. Mọi cửa sổ kể cả Login/Popup/Detached ghi DEMO MODE. Mock reset có seed để tái hiện lỗi.

## 8. Real Mode — chỉ sau cổng tích hợp
Khảo sát các endpoint/DTO/auth/quyền/realtime trên source hiện tại. API_GAP_ANALYSIS ghi: chức năng, contract/endpoint đã kiểm, khả năng, phần thiếu, cách UI hiển thị, quyết định chủ dự án. Không tự mở endpoint, migration hay tái sử dụng connection string.

| Gap khởi tạo | Xử lý trước tích hợp |
|---|---|
| GAP-01: In Progress/Resolved/Assign | Theo state thật; ẩn/Unsupported phần chưa có |
| GAP-02: tổ chức nhiều cấp/Line/sensor | Kiểm model và API; không sửa DB |
| GAP-03: aggregate history/stats | Unsupported; không tính từ một trang history |
| GAP-04: cursor realtime/replay | Xác minh; snapshot-only nếu thiếu bảo đảm |
| GAP-05: media/GIS/offline provider | Kiểm API, native lifecycle và license |
| GAP-06: health/automation/admin quyền | Capability từng chức năng; không suy từ UI Server |
| GAP-07: nhãn Priority 0–4 | Giữ P0…P4, xin ánh xạ nhãn nghiệp vụ |

TLS/certificate validation không bypass. Token/password không plaintext/log; nếu cần persistent credential, đề xuất Windows credential protection và duyệt riêng. Preference không nhạy cảm ở LocalAppData kho riêng ClientV2; không sửa server config ProgramData hoặc client cũ. Log redact endpoint credential và payload nhạy cảm.

## 9. Hiệu năng và kiểm thử
Mục tiêu khảo sát tải từ chat: 1.000 trạm, 10.000 thiết bị, 100.000 IO, 1.000.000 history records. Đây là kích thước dataset test, không cam kết hiệu năng.
- Virtualization + recycling, paging/lazy tree, batch changes; không rebuild toàn grid mỗi event.
- Camera chỉ active panel, decoder limit cần đo và duyệt, không tự dùng DLL spike còn rò handle.
- Đo startup, query latency, dispatcher stalls, CPU/memory/handles, thời gian đóng tab/logout. Ghi máy, build, seed, DPI, thời lượng và kết quả.
- Unit test count/scope/Unknown/state transition/query cancellation/dedup/lifecycle; architecture test chặn WPF ở Presentation và DB/Server ở Client.
- Test UI riêng Mock; test tích hợp thật cần môi trường và phạm vi được duyệt. Không chạy test có tác động DB/thiết bị chỉ vì test tồn tại.
