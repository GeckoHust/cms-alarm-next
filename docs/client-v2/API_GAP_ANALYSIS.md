# API gap — khảo sát tĩnh Client V2
Ngày 2026-12-10 · Chưa gọi API/mạng. Mốc source theo CURRENT_SYSTEM_REVIEW.
“Chưa thấy” nghĩa không tìm thấy implementation trong repo khảo sát; không khẳng định endpoint của deployment khác. Đường dẫn có trong SDK comment không được coi đã tồn tại.

| Nhu cầu | Bằng chứng source | Gap / xử lý |
|---|---|---|
| Login/logout/token/refresh | Desktop AuthenticationServices Fake/Unavailable; ServerConsoleAuthService là dịch vụ nội bộ | Chưa có auth HTTP adapter/endpoint được xác minh; P1 mock |
| Quyền/scope session | Core Permissions có devices.manage, arming.control, map.edit…; UserSession client chỉ 2 trường | Chưa có contract scope và quyền module Client; mock capability riêng, không giả là quyền Server |
| Health/live | ServerHealthClient gọi health/live; Server Program WinForms | Chưa thấy endpoint phục vụ; P1 mock probe; không tái dùng bool health cho mọi lỗi |
| Snapshot monitor | IMonitorFeed.GetSnapshotAsync; UnsupportedMonitorFeed | /api/v1/monitor/snapshot là dự kiến trong comment; P1 snapshot MockWorld |
| Realtime/replay/cursor | IMonitorFeed comment TB-03, chưa method subscribe; không thấy MapHub/AddSignalR | Chưa có stream/cursor thực; P1 sự kiện giả + nhãn mô phỏng |
| Nhận/trả/đóng vụ | MonitorContracts có State và Version; chưa service command trong SDK | Không suy ra endpoint từ enum; P1 không thao tác vụ |
| ARM/output | ArmControl nội bộ Server; chưa adapter Client | Giữ ngoài P1, tích hợp sau cổng riêng |
| Tổ chức/trạm/Line | DeviceSite và DeviceDraft; code ghi Bỏ Line | Dùng site trong P1; không xây entity Line. Tổ chức nhiều cấp cần quyết định trước UI-10 |
| Thiết bị/sensor | Snapshot có DeviceStatusDto; UI Server có device/channel catalog | Chưa thấy API danh mục IO đầy đủ; mock input ID riêng, không đếm device thay sensor |
| Maps/GIS | IMapApi + UnsupportedMapApi; save viewport có expectedRevision | Routes maps chỉ dự kiến; P1 dùng Station Grid, không tải tile |
| Camera/media | Catalog nội bộ và HTTP clients đi tới VMS; VmsCoreHookServer loopback | Không phải media API Client Gateway; P1 placeholder “Chưa tích hợp camera” |
| History/export | RecentEvents trong snapshot | Không đủ history/paging/export; P1 không tải/xuất; pha sau cần contract |
| Statistics | Không thấy IStatsApi trong danh mục SDK | Mock aggregate cùng dataset; Real Unsupported khi chưa có API |
| Rule/schedule/notification | RuleCatalog/ContactCatalog nội bộ Server | Chưa có Client adapter/endpoint xác minh; ngoài P1 |
| Users/role/audit/settings | UserCatalog/ServerConsoleAuthService/SystemSettingsCatalog nội bộ | Không gọi in-process từ V2; ngoài P1 |
| Health CPU/RAM/DB | SystemMetrics/DatabaseStatusMonitor phía Server | Không lấy CPU máy Client thay Server; P1 thông tin DEMO |

## Quyết định tương thích
1. State hiển thị New/Acknowledged/Closed; không thêm InProgress/Resolved vào hợp đồng.
2. Priority giữ P0…P4, P4 cao nhất. Chưa gắn 5 giá trị vào 4 nhãn mới.
3. SiteKey.Local (Guid.Empty) là site hợp lệ, không dùng làm sentinel filter rỗng.
4. Phân biệt AllAuthorized, SelectedIds và None/NotLoaded; None trả rỗng, NotLoaded không tải.
5. Tầng Line đã bị bỏ ở hệ thống hiện tại; đề xuất bỏ tầng này khỏi mô hình chạy P1, phần thiết kế quản lý cần cập nhật sau duyệt.
6. Không có API là trở ngại tích hợp thật, không cản prototype Mock. Không cấp quyền sửa Server/DB qua kế hoạch Client.

## Điều kiện mở tích hợp
Có source endpoint/DTO/version/auth/scope cụ thể; kiểm môi trường dev được phép, kiểm quyền ở Server và freshness/reconnect semantics; có phiếu riêng cho từng adapter. Nếu Server vẫn giữ nguyên hiện trạng, Client V2 chỉ đạt bản Mock, không thể tuyên bố sản phẩm kết nối thật hoàn chỉnh.
