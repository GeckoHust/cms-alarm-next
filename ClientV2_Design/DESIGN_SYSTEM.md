# Design System — Hybrid Client V2
Phiên bản 1.0. Định hướng Hybrid đã duyệt; token chi tiết là baseline để dựng prototype, chờ duyệt qua UI_APPROVAL. Nguồn duy nhất về token trong gói.

## 1. Ngôn ngữ thiết kế
Ứng dụng giám sát desktop mật độ thông tin vừa đủ, đọc được khi trực 24/7. Navy, blue, cyan cho cấu trúc; đỏ/cam/vàng dành cho cảnh báo. Ít gradient, glow, shadow; bo góc vừa phải. Trạng thái luôn có icon + chữ, không dựa vào màu. Không ép mọi màn hình thành dashboard nhiều card.

Dark mặc định. Light chuyển ngay trên toàn bộ cửa sổ, dialog, popup, tooltip và chart; không mất lựa chọn, filter hay workspace. Theme preference theo tài khoản/máy trong kho riêng Client V2.

## 2. Token màu
Dark lấy từ prompt project mới; Light và màu bổ sung là đề xuất kỹ thuật cần duyệt. Giá trị semantic là màu nhấn/viền/icon, không mặc định là màu chữ nhỏ trên mọi nền.

| Token | Dark | Light (đề xuất) |
|---|---|---|
| Background | #0B1523 | #F3F6FA |
| Sidebar | #0D1B2A | #E9EFF6 |
| Surface | #132337 | #FFFFFF |
| SurfaceHover | #1B3048 | #E5EFFB |
| Border | #294057 | #CBD5E1 |
| Primary | #168BFF | #0068CC |
| Accent | #00C8E8 | #007D91 |
| TextPrimary | #F1F5F9 | #142337 |
| TextSecondary | #94A3B8 | #475569 |
| Success | #22C55E | #15803D |
| Critical | #EF4444 | #B91C1C |
| Warning | #F97316 | #C2410C |
| Medium | #EAB308 | #856100 |
| Offline | #64748B | #526174 |
| Armed | #06B6D4 | #007F91 |
| Disarmed | #94A3B8 | #475569 |
| Unknown | #B5A6D9 | #69518F |
| FocusRing | #00C8E8 | #0068CC |

Dùng ResourceDictionary Dark/Light và DynamicResource. Token gồm Brush, Thickness, CornerRadius, FontSize; không viết hex trong View. Các cặp foreground/background phải đo tương phản trên component thực tế: mục tiêu chữ thường ≥4,5:1, chữ lớn ≥3:1; icon điều khiển/focus ≥3:1. Không tuyên bố bảng đã qua kiểm contrast khi chưa render. Nút nền Primary/Critical chọn màu chữ đã đo; không mặc định chữ trắng trên xanh sáng.

## 3. Ngữ nghĩa trạng thái
| Chiều trạng thái | Giá trị | Biểu diễn |
|---|---|---|
| Kết nối | Online / Degraded / Offline / Unknown | xanh lá / cam / xám / tím xám; nhãn riêng |
| Bảo vệ | Armed / Disarmed / Unknown | cyan / trung tính / dấu hỏi |
| Tín hiệu | Normal / Alarm / Unknown | xanh lá / đỏ / dấu hỏi |
| Xử lý vụ | New / Acknowledged / Closed | badge chữ, không thay màu mức độ |
| Dữ liệu | Loading / Current / Stale / Unsupported / Error | spinner hoặc banner, timestamp và lý do |
| Lệnh | Pending / Succeeded / Failed / Unknown | tiến độ, kết quả hoặc yêu cầu đối soát |

Offline là đã biết mất kết nối, Unknown là chưa xác định; không gộp. Stale là độ mới dữ liệu, có thể cùng tồn tại với trạng thái Online trong snapshot cũ. Không biểu diễn trạng thái cũ thành kết nối trực tiếp.

Priority hiện tại 0–4, 4 cao nhất. Hiển thị P0…P4 nguyên giá trị đến khi chủ dự án duyệt nhãn business tương ứng Critical/High/Medium/Low; không tự gộp năm giá trị thành bốn mức. P0 trong dữ liệu không phải mức lỗi P0 của quy trình review. Phân biệt IncidentKind Alarm và Fault.

## 4. Kích thước chuẩn
Tất cả là DIP của WPF, không phải pixel vật lý. Bộ số prompt mới được dùng để thay các số sơ bộ 52/220/36/28 trong chat trước.

| Thành phần | DIP |
|---|---:|
| Header | 56 |
| Sidebar mở / thu | 230 / 56 |
| Workspace Tabs | 40 |
| Status Bar | 30 |
| Page Toolbar | 48 (tối thiểu; có thể xuống hàng) |
| Button / Input tiêu chuẩn | 36 |
| Button compact | 32 |
| DataGrid row tiêu chuẩn / compact | 38 / 34 |
| Card radius | 6–8 |
| Panel gap / padding | 12–16 |
| Icon | 16 / 20 / 24 |

Spacing scale đề xuất 4/8/12/16/24/32. Font Segoe UI, body 13–14, panel heading 14–16, page heading 20–24, KPI 28–36. Không giảm font để ép vừa nội dung; ưu tiên thu panel phụ, chuyển tab, cuộn vùng hoặc column chooser.

Màn hình đích 1920×1080; hỗ trợ 1366×768, 2560×1440, 3840×2160. Ở 1920×1080 tại 100% DPI, content còn khoảng 1690×954 DIP trước padding/toolbar. Ở DPI cao, diện tích logic giảm: bố cục theo ActualWidth, không đoán theo độ phân giải vật lý. Kiểm 100/125/150/200%; không yêu cầu mọi panel cùng hiện trên vùng logic nhỏ.

## 5. Bố cục thích ứng và đa màn hình
- Header cố định; search chuyển nút mở ô tìm kiếm khi hẹp; theme/ngôn ngữ có thể vào overflow, alarm badge luôn nhìn thấy.
- Sidebar thu về icon có tooltip và tên accessibility. Không làm mất menu đang chọn.
- Dashboard: rộng dùng ba vùng; hẹp gộp camera vào panel chi tiết, bản đồ/grid và danh sách xếp dọc hoặc tab. Alarm Center ưu tiên danh sách vụ.
- DataGrid cuộn/ẩn cột tùy chọn, giữ thời gian, nguồn, ưu tiên và trạng thái. Toolbar wrap, không cắt nút xác nhận.
- Splitter có min-width, lưu tỷ lệ; khôi phục tỷ lệ trong miền hợp lệ.
- Cửa sổ phụ theo session, đóng khi logout. Khi rút màn hình, đưa cửa sổ về vùng nhìn thấy. Detach tab là giai đoạn sau, không chặn bốn màn đầu.

## 6. Component và hợp đồng hiển thị
| Nhóm | Component | Quy tắc |
|---|---|---|
| Chỉ số | KpiCard, ChartPanel | Value nullable + Availability + UpdatedAt + DrillDown; Unknown hiện “—” |
| Trạng thái | StatusIndicator, StatusBadge, SeverityBadge | Nhận enum semantic; icon, chữ, tooltip; không tự suy luận nghiệp vụ |
| Thực thể | StationCard, DeviceCard, SensorCard, AlarmCard | ID ổn định; trạng thái độc lập; không đếm lại bằng text |
| Danh sách | AlarmList, DataGrid, PaginationControl | Virtualization, sort ổn định, giữ selection theo ID |
| Điều hướng | OrganizationTree, DeviceTree, WorkspaceTab | Lazy load, scope có kiểu rõ, key không trùng |
| Bộ lọc | SearchBox, FilterBar, DateRangePicker | Debounce, hủy query cũ, trạng thái filter hiển thị được |
| Khung | PageHeader, PropertyPanel | Tiêu đề, breadcrumb, action và quyền |
| Phản hồi | LoadingOverlay, EmptyState, ErrorState, OfflineState | Có lý do và retry phù hợp; không che alarm badge toàn app |
| Tương tác | ConfirmationDialog, NotificationPanel | Focus hợp lệ; Enter không tự chạy lệnh nguy hiểm |
| Cá nhân hóa | ThemeSwitcher, LanguageSwitcher | Lưu lựa chọn, cập nhật toàn ứng dụng |

Ưu tiên WPF native và gói sẵn có đã kiểm; kiểm license/version trước thêm dependency. Không lấy logo/icon của hãng tham khảo. Map và media qua abstraction; Mock dùng sơ đồ/vector đơn giản, nhãn minh họa rõ.

## 7. Localization và accessibility
- Chuỗi UI qua resx riêng V2, đủ VI/EN; không sửa resx Client cũ để phục vụ V2. Nếu dùng khóa chung đa sản phẩm mà cần sửa ngoài phạm vi, xin mở rộng phiếu.
- Resource key tiếng Anh; comment/log tiếng Việt. DateTimeOffset UTC ở model, chuyển múi giờ khi hiển thị; định dạng số/ngày theo culture.
- Tooltip, thông báo lỗi, validation, tiêu đề dialog, tên chart/series đều dịch.
- Keyboard: Tab order theo luồng đọc, focus rõ, Esc đóng overlay không đóng vụ; Ctrl+Tab chuyển workspace là đề xuất cần kiểm xung đột.
- AutomationProperties.Name cho icon button; thông báo lỗi gắn với field; không dùng animation nhấp nháy liên tục.
- Chart có legend, đơn vị, khoảng thời gian, múi giờ, dữ liệu dạng bảng thay thế; khoảng thiếu dữ liệu để gap, không điền 0.

## 8. Hồ sơ nghiệm thu component
Mỗi component: preview Dark/Light, VI/EN, keyboard, trạng thái loading/empty/error/disabled, kích thước nhỏ nhất và dữ liệu dài. Design System chỉ được chốt khi chủ dự án duyệt screenshot và các giới hạn kiểm chứng.
