# HT-01 — Trang Hệ thống: lõi cấu hình, khung 4 tab, tab Đơn vị sử dụng

Người triển khai: **Codex** (`codex exec`, 2026-12-05). Người review: **Claude**.

## Vòng 1
- Mốc code/kế hoạch: `main` tại `9c1e51a` (kế hoạch + phiếu) + thay đổi **chưa commit** của Codex (20 tệp: 14 tệp mới, 9 tệp sửa trong `src/`, `tests/`, phiếu).
  Ngoài phạm vi, không xét: `launchSettings.json` (chủ dự án / `--no-device-gateway`), `tiendotrienkhai.md` (Claude).
- Phạm vi và tệp chính: `docs/tasks/HT-01-khung-trang-he-thong.md` mục "Được sửa"; kế hoạch `docs/Ke-hoach-he-thong.md` mục 4, 5.1.
  - Core `Settings/{Model,Ports,UseCases}`; Infrastructure `Settings/EfSystemSettingsStore.cs`; Server `Settings/*`, `Demo/DemoEnvironment.cs`, `Program.cs`.
  - Server.Ui `Data/SystemSettings.cs`, `Pages/SystemPage.cs`, `Pages/SystemOrganizationPanel.cs`, `Localization/SystemFormat.cs`, `UiServices`, `UiOperation`,
    `PageCatalog`, hai resx.
  - Test `SystemSettingsServiceTests`, `SystemSettingsStoreTests` (tích hợp), `SystemPageTests`.
- Tiêu chí nghiệm thu: phiếu HT-01 mục "Yêu cầu" 1–20, "Tự kiểm".
- Điểm cần soi: fail-closed quyền (giao diện + lõi); revision chống ghi đè; ghi không rõ kết quả ⇒ đọc lại, báo một lần; khoá xem không lộ dữ liệu;
  SQL tham số hoá, một giao dịch + `audit_log`; DTO JSON public không lồng; nhật ký không chứa điện thoại / email; VI / EN; CRLF / BOM.
- Kiểm chứng đã có / môi trường chạy an toàn: Codex build 0 cảnh báo; test Core / Infrastructure / DeviceGateway / MapView đạt; bộ Server.Ui toàn phần
  bị ngắt trong sandbox của Codex (test cũ dựng MainForm hết giờ). Claude chạy lại ngoài sandbox với `--artifacts-path` riêng. Không chạy test PostgreSQL
  (chưa được phép), không chạy Server thật.
