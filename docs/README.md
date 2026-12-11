# Chỉ mục tài liệu

Tài khoản Claude mới / người mới: đọc theo thứ tự **1 → 1b → 2 → 3**, sau đó chỉ đọc phiếu được giao.

## Hiện hành — làm theo

| # | Tài liệu | Nội dung |
|---|---|---|
| 1 | `../CLAUDE.md` (+ `quy-tac-chung.md` nạp kèm) | Quy trình, quy tắc, build, quy tắc phụ thuộc, lỗi đã gặp |
| 1b | `../tiendotrienkhai.md` (nạp kèm `CLAUDE.md`) | Việc đang dở (tệp đang sửa, bước tiếp theo), chờ chủ dự án, chờ Codex review — bàn giao giữa hai tài khoản Claude |
| 2 | `Lo-trinh-trien-khai.md` | **Nguồn duy nhất** về giai đoạn, hai luồng, phiếu việc, quyết định còn mở |
| 3 | `Cau-truc-du-an-cms-alarm-next.md` | Cấu trúc repo, project, quy tắc phụ thuộc, quy ước |
| — | `Cau-truc-Server-chi-tiet.md` | 6 vai trò, luồng xử lý, cài đặt, bảo trì, chạy máy nhỏ |
| — | `Ke-hoach-lien-ket-server.md` | Liên kết server: thêm site từ xa, đồng bộ kéo, thao tác từ trung tâm (duyệt 2026-11-24, chưa code) |
| — | `Ke-hoach-device-gateway.md` | Device Gateway: chuyển code từ backup, mã kết nối Guid (DG-01), nối vào Server (DG-02) — duyệt 2026-11-26 |
| — | `Ke-hoach-quan-ly-site.md` | Giao diện Server quản lý theo site (kiểu web admin VMS Pro), site Local, ARM theo site — GD-05a…j xong 2026-12-04, chờ review |
| — | `Ke-hoach-client-truc-ban.md` | Client WPF trực ban: tư vấn giao diện, cách client lấy dữ liệu qua Server, chia giai đoạn C1–C3, phiếu TB-01…13 — duyệt 2026-12-05 |
| — | `Ke-hoach-ban-do.md` | Bản đồ mặt bằng trên Server UI: lõi, CSDL, bộ vẽ `MapView`, trang xem / sửa, báo động trên bản đồ (MAP-01…06) — duyệt 2026-11-25 |
| — | `Ke-hoach-ban-do-gis.md` | Bản đồ đợt 2: hoàn thiện mặt bằng (MAP-06, client TB-09 / TB-10) + bản đồ GIS nền ViewPro Map Server (GIS-01…05), đối chiếu bản đồ VMSPro.Client, nền GIS GMap.NET — duyệt 2026-12-05 |
| — | `Ke-hoach-ban-do-client-vmspro.md` | Bản đồ client WPF theo VMSPro.Client: bố cục nút nổi, thao tác, nền Google / OSM / Map Server, tải trước / offline, lưu khung, Ctrl + kéo chọn vùng — duyệt 2026-12-06 |
| — | `Ke-hoach-dashboard-client.md` | Dashboard (Tổng quan) trên client WPF: cửa sổ riêng, ô số + lưới site + biểu đồ tự vẽ, hợp đồng `IStatsApi`, phiếu TQ-01…05 — chờ duyệt 2026-12-06 |
| — | `client-v2/`, `../ClientV2_Design/` | **Client WPF V2** (`CMSAlarmNext.Client*`): thiết kế, lộ trình P0–P6, trạng thái, báo cáo kiểm thử. Client WPF cũ `CmsAlarmNext.Desktop` **đã gỡ 2026-12-11** (backup: tag `backup/desktop-client-v1`); `Ke-hoach-client-truc-ban.md`, `Ke-hoach-ban-do-client-vmspro.md`, `Ke-hoach-dashboard-client.md` và phiếu TB-*, TQ-*, VMC-*, GIS-05 chỉ còn giá trị tham khảo hành vi |
| — | `adr/` | Quyết định kiến trúc đã chốt |
| — | `tasks/` | Phiếu việc (mẫu: `tasks/README.md`) |
| — | `reviews/` | Review Claude ↔ Codex (quy trình: `reviews/README.md`) |
| — | `quy-tac-chung.md` | Quy tắc chung của chủ dự án (chép từ hồ sơ người dùng) |

## Căn cứ — đọc khi cần lý do

| Tài liệu | Nội dung |
|---|---|
| `Tu-van-cau-truc-Server-doi-chieu-hang.md` | Vì sao chia 6 vai trò — đối chiếu Genetec, Milestone, Bosch BIS, HikCentral, Manitou, UL 1981 |
| `Review-ke-hoach-cms-alarm-next.md` | Kiểm kê chức năng bản cũ → module bản mới; câu hỏi mở Q7–Q12 (phạm vi GĐ2) |

## Lịch sử — không làm theo trực tiếp

| Tài liệu | Ghi chú |
|---|---|
| `lich-su/Tu-van-CMS-Next-kien-truc.md` | Tư vấn ban đầu. Mục 3–4 (Edge tách riêng, MQTT, React/React Native) **đã bị thay**; mục 2 (nghiệp vụ), 7b (quản lý IO), 8 (quyết định) vẫn là căn cứ |
| `lich-su/Ke-hoach-cms-alarm-next-giai-doan-0.md` | Kế hoạch GĐ0 cũ (thử nghiệm ADAM, video web, kịch bản) — phần còn giá trị đã chuyển vào lộ trình (G1-B1, G1-B3, G1-D) |
