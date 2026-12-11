# V2-03 — Client V2: làm lại Dashboard (Tổng quan) theo phong cách thống kê sự kiện, chạy Mock — 2026-12-11
Trạng thái: **Đã commit ("V2-03: …", nhánh `main`), chờ chủ dự án kiểm cửa sổ thật + Codex review** (Q1–Q5 duyệt theo đề xuất 2026-12-11).
Người triển khai: Claude (mặc định). Người review: Codex. Chủ dự án duyệt UI.
Căn cứ: mockup đã duyệt `docs/ui-preview/client-v2/mockups/dashboard-thong-ke.html` (2026-12-11); `ClientV2_Design/CLIENT_ARCHITECTURE.md` (mục 4, 7);
`docs/client-v2/API_GAP_ANALYSIS.md` (dòng Statistics: chưa có `IStatsApi` ⇒ Mock, Real = Unsupported).

## 1. Mục tiêu
Thay nội dung Dashboard hiện tại (6 ô KPI + lưới trạm + hàng đợi + xu hướng 8 cột + khung camera) bằng bố cục mockup:
thanh lọc kỳ → donut trạng thái + xu hướng xếp chồng → mức ưu tiên + top 10 nguồn + top 10 loại → lưới trạm + hàng đợi ưu tiên.
Giữ nguyên hành vi đã có: phạm vi trạm fail-closed, chống phản hồi cũ / muộn, trạng thái dữ liệu (Loading / Empty / Error / Stale / Unsupported / NoPermission),
Unknown không hiển thị là 0, lưu phạm vi + kỳ theo tài khoản, drill-down sang module khác.

## 2. Thiết kế
**Hợp đồng (Presentation, phía client — không phải API Server):**
- `IStatisticsService.QueryAsync(StatisticsQuery query, CancellationToken)` → `AlarmStatistics`: số theo trạng thái (Mới / Đã nhận / Đã đóng), theo nhóm ưu tiên × trạng thái,
  chuỗi xu hướng (mốc, số theo nhóm, cờ "chưa tới"), top 10 nguồn (số theo nhóm), top 10 loại, `Revision`, `UpdatedAt`, `Supported`.
  Lý do tách khỏi snapshot: thống kê tuần / tháng là tổng hợp phía Server (khi có API), không tải toàn bộ vụ về client.
- Snapshot hiện có (`IMockBackend.QueryAsync`) vẫn cấp lưới trạm + hàng đợi.
- `Incident` thêm `AlarmType` (khoá loại, có thể rỗng = "Khác") — chỉ trong model client / Mock; Real chưa có nguồn ⇒ top loại Unsupported.

**Logic thuần, test được (Presentation, không WPF):** `StatisticsProjection` — lọc phạm vi, gom nhóm ưu tiên, sắp top 10 (số giảm dần, tie-break tên),
tính phần trăm làm tròn không lệch tổng, chuỗi xu hướng theo kỳ; `ChartLayout` — thang trục "đẹp", toạ độ điểm / cột / cung donut theo kích thước (để vẽ bằng WPF `Path`, không thư viện biểu đồ).

**Mock (Services):** `MockStatistics` sinh vụ theo seed cố định cho 30 ngày (12 trạm, 4 thiết bị / trạm, DI, 10 loại), cùng dataset với snapshot để số khớp
(vụ mở trong thống kê = vụ trong hàng đợi). Kịch bản Empty / Error / Unsupported / Stale như Dashboard hiện tại.

**WPF:** `DashboardView.xaml` dựng lại theo lưới mockup; điều khiển vẽ nhẹ `DonutChart`, `StackedAreaChart`, `StackedColumnChart`, thanh ngang bằng `ItemsControl`
(DependencyProperty nhận dữ liệu đã chiếu; đo lại khi đổi kích thước; tooltip WPF). Màu theo token theme (thêm `LowPriorityBrush` vàng vào Dark / Light).
Làm mới tự động theo tần suất (1 / 5 phút / tắt) bằng `DispatcherTimer` trong View được hủy khi đóng tab; không chồng yêu cầu (giữ cơ chế loại phản hồi cũ).

## 3. Câu hỏi cho chủ dự án (đề xuất in đậm)
1. **Nhóm ưu tiên:** Cao = P4–P3 · Trung bình = P2 · Thấp = P1–P0 như mockup — **đồng ý**?
2. **Kỳ:** **Thời gian thực = từ 0 h hôm nay tới hiện tại (theo giờ máy trạm), theo giờ; Ngày = 24 h gần nhất, theo giờ; Tuần = 7 ngày gần nhất, theo ngày;
   Tháng = 30 ngày gần nhất, theo ngày.** Kỳ đã lưu cũ 24 h / 7 ngày ánh xạ sang Ngày / Tuần.
3. **Bỏ 6 ô KPI và khung camera xác minh** như mockup? Đề xuất **bỏ**: ARM / kết nối đã có ở Lưới trạm, số vụ mới ở chuông header, camera đã có tab Camera.
4. **Loại báo động** cho Mock: Xâm nhập, Mở cửa trái phép, Mất kết nối thiết bị, Cháy / khói, Phá hoại thiết bị, Mất điện lưới, Nút khẩn cấp, Pin yếu, Lỗi đầu vào, Khác
   — **dùng danh sách này** (Server chưa có trường loại ⇒ chế độ thật hiện "Chưa hỗ trợ")?
5. **Bấm vào biểu đồ** (đoạn donut, cột ưu tiên, thanh nguồn / loại): **mở tab Báo động kèm bộ lọc tương ứng** (qua `DrillCommand` hiện có; trước khi V2-02 xong thì tab báo "chưa triển khai" nhưng giữ ngữ cảnh).

## 4. Tệp dự kiến
- Presentation: `Contracts/ClientContracts.cs` (IStatisticsService, query / kết quả), `Models/MonitorModels.cs` (`AlarmType`, model thống kê),
  `Modules/Dashboard/StatisticsProjection.cs`, `Modules/Dashboard/ChartLayout.cs` (mới), `Modules/Dashboard/DashboardViewModel.cs`, `Modules/Home/ClientViewModel.cs` (lưu kỳ, ánh xạ 24 / 168).
- Services: `Mock/MockStatistics.cs` (mới), `Mock/MockBackend.cs` (dùng chung dataset).
- WPF: `Modules/Dashboard/DashboardView.xaml(.cs)`, `Shared/Charts/*.cs` (mới: donut, vùng xếp chồng, cột xếp chồng), `Shared/Themes/Dark.xaml`, `Light.xaml`, `Controls.xaml`,
  `App.xaml.cs` (DI), `Resources/Strings.resx`, `Strings.en-US.resx`.
- Test: `tests/CMSAlarmNext.Client.Presentation.Tests/StatisticsTests.cs` (mới), `ClientTests.cs`; `Services.Tests/MockStatisticsTests.cs` (mới); `Ui.Tests/PreviewTests.cs` (ảnh 04-dashboard-*).
- Tài liệu: `docs/client-v2/IMPLEMENTATION_STATUS.md`, `TEST_REPORT.md`, ảnh `docs/ui-preview/client-v2/p1/04-dashboard-*`, `tiendotrienkhai.md`.
- **Không sửa:** Server, Core, Infrastructure, DB, `Client.Sdk`, `Directory.Packages.props` (không thêm thư viện biểu đồ), `lib/vxplayer`, `spikes/`.

## 5. Tự kiểm
- Build solution 0 cảnh báo (`--artifacts-path .run\client-v2-artifacts`).
- Test logic: tổng donut = tổng cột ưu tiên = tổng xu hướng = số vụ trong kỳ; phạm vi rỗng ⇒ không số liệu (fail-closed); trạm ngoài quyền không lọt vào top nguồn;
  top 10 ổn định khi bằng số; phần trăm cộng đúng 100; giờ tương lai đánh dấu "chưa tới", không tính 0 vào tổng; Unsupported không hiện 0;
  phản hồi cũ không đè phản hồi mới khi đổi kỳ / phạm vi nhanh; đóng tab dừng hẹn giờ làm mới; ánh xạ kỳ đã lưu 24 / 168.
- `ChartLayout`: thang trục, toạ độ khi kích thước 0 / rất nhỏ không ném lỗi.
- Ảnh WPF Dark / Light × VI / EN ở 1920×1080 và 1366×768 cho cả 4 kỳ + trạng thái Empty / Error / Unsupported; so với mockup.
- Chưa kiểm được trong phiếu: DPI thực / hai màn hình, số liệu Server thật (chưa có API thống kê).

## 6. Kết quả
2026-12-11 — Claude:
- Hợp đồng `IStatisticsService` + `StatisticsQuery` / `AlarmStatistics` / `StatBucket` / `StatRow`, kỳ `StatsPeriod`; `Incident.AlarmType` (client / Mock).
  Bỏ `DashboardProjection.Trend` / `TrendBucket` (thay bằng thống kê).
- Logic thuần `StatisticsProjection` (nhóm ưu tiên, cửa sổ kỳ theo múi giờ, top 10, phần trăm tổng 100) + `ChartLayout` (thang trục, toạ độ, cung donut, bước nhãn).
- `MockBackend` thêm `IStatisticsService`: 30 ngày vụ (~9 000) cùng tập với snapshot; snapshot giám sát chỉ trả vụ còn mở + 24 h gần nhất. 10 loại có trọng số.
- `DashboardViewModel` viết lại: kỳ Thời gian thực / Ngày / Tuần / Tháng (lưu `Hours` 0 / 24 / 168 / 720; giá trị lạ ⇒ Thời gian thực), làm mới 1 / 5 phút / tắt,
  phạm vi = quyền ∩ lựa chọn (rỗng ⇒ không truy vấn), không hiển thị thống kê của kỳ / phạm vi cũ khi đang chờ hoặc lỗi, Unsupported hiện "—".
  Drill: `Alarms` với `scope=…;period=…;filter=state:/source:/type:…`. Bỏ 6 ô KPI và ô camera.
- WPF: `Shared/Charts/Charts.cs` (DonutChart, StackedAreaChart, StackedColumnChart, StackedBar — OnRender, tooltip, nhấp để drill); `DashboardView` dựng lại theo mockup;
  hẹn giờ 15 s do View sở hữu (dừng khi Unloaded); xếp dọc khi hẹp (<1100 / <1250 px). `LowPriorityBrush` Dark `#EAB308` / Light `#CA8A04`.
- resx: thêm 32 khoá VI / EN, bỏ 12 khoá KPI / camera cũ.
- Harness UI: bơm Dispatcher trước khi đo layout (trước đó số trên chuông "13" bị vẽ thành "1" ở lượt sau do layout đo trước khi dữ liệu đổi).
- Tự kiểm: build solution 0 cảnh báo; Presentation 49/49 (mới `StatisticsTests` 24 ca), Services 19/19 (mới `MockStatisticsTests` 7 ca), UI 1/1.
  Ảnh `docs/ui-preview/client-v2/p1/04-dashboard-*`: Dark / Light × VI / EN ở 1920 và 1366; Ngày / Tuần / Tháng; Error (Stale giữ số cũ) / Empty / Unsupported.
- Chưa kiểm: cửa sổ thật (nhấp drill, tooltip, hẹn giờ), DPI thực / hai màn hình; số liệu Server thật (chưa có API thống kê). Trang Alarms chưa đọc `filter` (V2-02).
