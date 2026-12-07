# Kế hoạch — Dashboard (Tổng quan) trên client WPF

> Ngày: 2026-12-06 · Trạng thái: **đã duyệt 2026-12-06** (Q1–Q8 theo đề xuất) · TQ-01 đã commit; TQ-01b (thêm tab Tổng quan ở vùng giữa — cách A, giữ cửa sổ riêng) xong mã, chưa commit · Người lập: Claude (tài khoản chính)
> Phiếu dự kiến: TQ-01…TQ-05 (viết khi được duyệt). Căn cứ: `Ke-hoach-client-truc-ban.md` (C1, hợp đồng Sdk mục 2.3, store mục 2.4),
> `Ke-hoach-quan-ly-site.md` mục 2.5 (Tổng quan hệ thống trên Server UI — để hai nơi dùng cùng chỉ số).

## 0. Hiện trạng (khảo sát code 2026-12-06, `7a44531`)

- Client chỉ có **một trang sau đăng nhập**: màn trực ban (`OperatorViewModel`) — site (trái), giữa 3 tab Bản đồ / Vụ / Site, hàng đợi (phải),
  nhật ký (dưới). `MainViewModel` điều hướng bằng `CurrentPage` (Login → trang chủ); phần đầu trang đặt ở `OperatorHeaderView`.
- Dữ liệu: `IMonitorFeed.GetSnapshotAsync` → `MonitorSnapshot` (site, trạng thái ARM + kết nối, thiết bị, vụ đang mở, sự kiện gần).
  Chưa có luồng realtime / `MonitorStore` (TB-03…TB-05), chưa có `IHistoryApi` (TB-11). Dữ liệu mẫu `SampleWorld` (12 site, đủ ca biên).
- Đã đủ để tính **phần "hiện tại"** của dashboard từ ảnh chụp. **Chưa có** nguồn cho phần **thống kê theo thời gian** (báo động theo giờ,
  thời gian phản hồi, top site) ⇒ cần hợp đồng Sdk mới (mục 3.2).
- Gói đã có: WPF-UI 4.3.0, CommunityToolkit.Mvvm. **Không có** thư viện biểu đồ.

## 1. Mục tiêu

Một màn hình nhìn là biết **toàn hệ thống đang thế nào** và **ca trực vừa qua ra sao**, dành cho trưởng ca / người giám sát, đặt được trên
màn hình thứ hai hoặc màn treo tường. Không thay màn trực ban: dashboard **chỉ xem**, bấm vào để chuyển sang màn trực ban xử lý.

## 2. Tư vấn giao diện

### 2.1 Đặt ở đâu — ba cách

| Cách | Ưu | Nhược |
|---|---|---|
| A. Tab thứ 4 "Tổng quan" ở vùng giữa màn trực ban | Ít việc nhất | Vùng giữa hẹp (≈ 700 px) — biểu đồ chật; tranh chỗ với Bản đồ / Vụ; không đặt được màn thứ hai |
| **B. Cửa sổ "Tổng quan" riêng** (như cửa sổ Tra cứu, kế hoạch trực ban 1.3) | Kéo sang màn thứ hai, nhớ vị trí; chế độ treo tường (toàn màn hình); không đụng bố cục trực ban | Thêm một cửa sổ cần quản lý (một bản duy nhất, đóng theo phiên) |
| C. Trang thay thế (chuyển qua lại Trực ban ↔ Tổng quan) | Rộng | Trực ban rời mắt khỏi hàng đợi khi xem — trái nguyên tắc "không cướp vùng làm việc" |

**Đề xuất B.** Nút "Tổng quan" trên `OperatorHeaderView` (cạnh Tra cứu sau này); cửa sổ mở một bản, đăng xuất ⇒ đóng.

### 2.2 Bố cục cửa sổ (≥ 1280 × 720, co giãn theo lưới)

```
┌ Tổng quan · cập nhật 10:21:05 ● Trực tiếp · Khoảng: [Ca hiện tại ▾] · [Toàn màn hình] ─────────────────────────────┐
├ HÀNG Ô SỐ (6 ô, bấm được) ────────────────────────────────────────────────────────────────────────────────────────┤
│ Báo động mở 5      │ Sự cố mở 2        │ Site ARM 8/12     │ Site mất KN 1+1   │ Thiết bị 41/45     │ Chờ lâu nhất  │
│ 3 mới · 2 đã nhận  │ 1 mới             │ 3 DISARM · 1 ?    │ hẳn · một phần    │ 4 mất kết nối      │ 07:42 (P4)    │
├ LƯỚI SITE (trái, ~60 %) ──────────────────────────────┬ CỘT PHẢI (~40 %) ────────────────────────────────────────┤
│ thẻ nhỏ mỗi site, màu theo trạng thái xấu nhất:       │ Báo động theo giờ (24 h): cột chồng Báo động / Sự cố     │
│ ▌Kho Long Biên    ARM  ● 2 BĐ                          │ Top 5 site nhiều báo động (khoảng đang chọn): thanh ngang│
│ ▌Hải Phòng        ?    ✕ mất kết nối                   │ Thời gian phản hồi: TB nhận / TB đóng, % nhận ≤ N phút    │
│ ▌Đống Đa          DISARM ●                             │ Kết quả đóng vụ: thanh 100 % theo mã kết quả              │
│ sắp: xấu nhất trước, rồi tên; lọc "chỉ site có vấn đề" │                                                          │
├ VỤ CHỜ LÂU NHẤT (5 dòng: ưu tiên, site, nguồn, đã chờ, người nhận) ─────────────────────────────────────────────────┤
```

- **Thứ tự "xấu nhất" của site** (một luật thuần, có test): Báo động mở > Sự cố mở > Mất kết nối hẳn > ARM không rõ > Mất một phần > Bình thường.
  Màu giữ nghĩa như Server UI (đỏ / cam / xám) và **luôn kèm icon + chữ**.
- **Không rõ ≠ 0**: ô số / biểu đồ chưa có dữ liệu hiện "—" + lý do ("Server chưa hỗ trợ", "Mất kết nối từ hh:mm:ss"), không hiện 0.
  ARM không rõ đếm riêng ("1 ?"), không gộp vào DISARM.
- **Bấm**: ô số → mở màn trực ban với bộ lọc tương ứng (vd hàng đợi tab Báo động); thẻ site / dòng vụ → chọn site / vụ trên màn trực ban
  và đưa cửa sổ chính lên trước. Dashboard **không có nút thao tác** (Nhận / ARM…).
- **Chế độ treo tường**: toàn màn hình, chữ to hơn (hệ số 1,25), ẩn nút, tự xoay vòng không cần — bỏ nếu chủ dự án không cần (Q4).
- Mất kết nối Server: cả cửa sổ xám + banner như màn trực ban; số liệu giữ nguyên kèm mốc "dữ liệu tới hh:mm:ss".

### 2.3 Biểu đồ: tự vẽ hay dùng thư viện

| Cách | Ưu | Nhược |
|---|---|---|
| **Tự vẽ** bằng WPF (`Rectangle`/`Path` trong `ItemsControl`, tính toạ độ ở Presentation) | Không thêm gói; theo đúng 5 bộ nền TB-14; toán trục / thang tính được unit test | Chỉ hợp cột / thanh đơn giản; tooltip, chú giải tự làm |
| LiveCharts2 (`LiveChartsCore.SkiaSharpView.WPF`) | Nhiều loại biểu đồ, hoạt ảnh | Kéo SkiaSharp (native, x64/x86); thêm một hệ theme; phải duyệt gói theo quy tắc ≥ 2 tuần + kiểm bản ổn định |

**Đề xuất tự vẽ**: dashboard chỉ cần cột chồng, thanh ngang, thanh 100 %. Khi cần đường xu hướng nhiều chuỗi mới xét thư viện (phiếu riêng).

## 3. Dữ liệu

### 3.1 Phần "hiện tại" — tính ở client từ ảnh chụp trực ban
- `DashboardSummary.From(MonitorSnapshot, now)` — hàm thuần trong `Desktop.Presentation/Dashboard/`: đếm vụ theo loại / trạng thái / ưu tiên,
  site theo ARM / kết nối, thiết bị, vụ chờ lâu nhất, trạng thái xấu nhất từng site.
- Dùng **chung một nguồn** với màn trực ban (không gọi snapshot lần hai): trước TB-05, `OperatorViewModel` giữ ảnh chụp và báo cho dashboard;
  sau TB-05, dashboard đọc `MonitorStore` ⇒ tự sống theo realtime. Số trên dashboard và hàng đợi **luôn khớp**.

### 3.2 Phần "thống kê theo thời gian" — Server tổng hợp
- Không tính ở client từ trang lịch sử (trang 100 dòng, trần 50 000 — sai khi dữ liệu lớn, nặng mạng).
- Hợp đồng mới trong `Client.Sdk`:
  `IStatsApi.GetDashboardStatsAsync(StatsQuery(From, To, SiteFilter, Bucket), ct)` → `DashboardStats` (cột theo giờ / ngày: số báo động, sự cố;
  top site; thời gian nhận / đóng: trung bình, trung vị, % trong ngưỡng; số vụ theo mã kết quả; `ComputedAt`).
- `SiteFilter` fail-closed: `All` phải chọn rõ; danh sách rỗng ⇒ không dòng nào (không hiểu là "tất cả").
- Mặc định `UnsupportedStatsApi` (như `UnsupportedMonitorFeed`); `Client.Sdk.Fake` có `SampleStats` theo seed, nhất quán với `SampleWorld`.
- API thật dự kiến (GĐ C2): `GET /api/v1/stats/dashboard?from&to&sites&bucket` — Server `GROUP BY date_trunc` trên bảng vụ / sự kiện
  (thời gian UTC, chia cột theo múi giờ hiển thị — Q9 kế hoạch trực ban).
- Làm mới: 60 s ± 10 s jitter + nút làm mới; yêu cầu mới huỷ yêu cầu cũ; lỗi ⇒ giữ số cũ, đánh dấu "cũ từ hh:mm".

## 4. Cấu trúc mã

```
Client.Sdk/Contracts/StatsContracts.cs, IStatsApi.cs          hợp đồng + UnsupportedStatsApi
Client.Sdk.Fake/SampleStats.cs                                 dữ liệu mẫu thống kê
Desktop.Presentation/Dashboard/                                DashboardSummary (thuần), SiteSeverity (luật xấu nhất),
                                                               ChartLayout (thang trục, toạ độ cột), DashboardViewModel
Desktop/Views/Dashboard/DashboardWindow.xaml(.cs), Charts/*.xaml   cửa sổ + control cột / thanh
Desktop/Resources/Strings*.resx                                khoá Dashboard_* (VI + EN)
tests/CmsAlarmNext.Desktop.Presentation.Tests/Dashboard/       test summary, severity, chart layout, VM (fake + unsupported + lỗi)
```

Presentation không tham chiếu WPF (test phụ thuộc hiện có giữ nguyên). Mở cửa sổ qua service (`IDashboardWindowService`) để VM test được.

## 5. Phiếu dự kiến (tiền tố TQ = Tổng Quan)

| Phiếu | Nội dung | Phụ thuộc | Tiêu chí / test chính |
|---|---|---|---|
| TQ-01 | `DashboardSummary` + `SiteSeverity` + cửa sổ Tổng quan (một bản, nhớ vị trí) với hàng ô số + lưới site + vụ chờ lâu nhất, nguồn là ảnh chụp đang có | — | Test đếm với `SampleWorld` (ARM ? tách riêng, Unknown ≠ 0); thứ tự xấu nhất; F5 VI + EN |
| TQ-02 | `IStatsApi` + DTO + `UnsupportedStatsApi` + `SampleStats`; DI chặn giả hai lớp như `IMonitorFeed` | — | Cùng seed ⇒ cùng số; DTO qua JSON không mất; Unsupported ⇒ thẻ "—" |
| TQ-03 | Control cột chồng / thanh ngang / thanh 100 % tự vẽ + `ChartLayout`; bốn thẻ biểu đồ; bộ chọn khoảng (Ca hiện tại / 24 h / 7 ngày) | TQ-02 | Test thang trục (0, rất lớn, một cột), nhãn VI/EN; chụp 5 bộ nền |
| TQ-04 | Bấm ô / thẻ / dòng ⇒ điều hướng màn trực ban; làm mới định kỳ + jitter + huỷ; trạng thái mất kết nối / dữ liệu cũ | TQ-01, TQ-03 | Test VM: huỷ yêu cầu cũ, lỗi giữ số cũ, điều hướng đúng bộ lọc |
| TQ-05 | Chuyển nguồn "hiện tại" sang `MonitorStore` (realtime); chế độ treo tường (nếu Q4 = có) | TB-05 | Số dashboard = hàng đợi sau chuỗi cập nhật giả |

TQ-01, TQ-02 làm song song được (khác tệp, trừ resx — làm tuần tự resx). Mỗi phiếu: build / test `--artifacts-path`, 0 cảnh báo, CRLF, VI + EN.

## 6. Bẫy

- Resx client dùng chung với VMC-2 / TB-16 (tài khoản khác) ⇒ ghi khối `tiendotrienkhai.md` trước khi sửa, không sửa chồng; thêm khoá cuối tệp.
- `OperatorHeaderView.xaml` có thể bị TB-16 (toàn màn hình) sửa ⇒ chỉ thêm một nút, phối hợp thứ tự.
- Định dạng số / ngày theo ngôn ngữ trong VM (binding WPF dùng `FrameworkElement.Language` — bẫy đã ghi ở kế hoạch trực ban).
- Cửa sổ thứ hai: `Owner` = cửa sổ chính để đóng theo; nhớ vị trí phải kiểm màn hình còn tồn tại (rút màn thứ hai ⇒ về màn chính).
- Hẹn giờ làm mới phải dừng khi đóng cửa sổ / đăng xuất (Dispose), không để tác vụ mồ côi.
- Chụp giao diện chỉ cửa sổ app (PrintWindow) — Gotcha 5.

## 7. Câu hỏi cho chủ dự án

| # | Câu hỏi | Đề xuất |
|---|---|---|
| Q1 | Đặt dashboard ở đâu (mục 2.1) | B — cửa sổ riêng |
| Q2 | Các chỉ số mục 2.2 đủ chưa? Bỏ / thêm gì (vd camera mất kết nối, vùng đang bỏ qua như Tổng quan Server UI) | Như mục 2.2; camera / vùng bỏ qua thêm khi hợp đồng Sdk có |
| Q3 | "Ca hiện tại" tính thế nào: theo giờ ca cố định (vd 6 h / 14 h / 22 h), theo lúc đăng nhập, hay chỉ dùng 24 h / 7 ngày | GĐ đầu chỉ 24 h / 7 ngày; ca cố định khi có cấu hình ca |
| Q4 | Có cần chế độ treo tường (toàn màn hình, chữ to)? | Có, ở TQ-05 |
| Q5 | Ai được xem: mọi trực ban hay chỉ trưởng ca / quản trị (quyền `dashboard.view`)? | Mọi người đăng nhập (GĐ C1 chưa có phân quyền thật) |
| Q6 | Ngưỡng "nhận kịp" để tính % (vd ≤ 2 phút) | 2 phút, đổi được trong Cài đặt sau |
| Q7 | Biểu đồ tự vẽ hay thêm thư viện (mục 2.3) | Tự vẽ |
| Q8 | Người triển khai: Claude (mặc định) hay giao Codex phiếu giao diện (TQ-03)? | Claude; Codex review |
