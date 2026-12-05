# HT-02 — Trang Hệ thống: tab Bảo mật — tự đăng xuất, khoá đăng nhập — 2026-12-05

Trạng thái: Chờ giao (sau HT-01 và HT-03 — cùng sửa `SystemPage.cs`, resx, lõi `Core/Settings`; kế hoạch `docs/Ke-hoach-he-thong.md` đã duyệt 2026-12-05)
Loại: Tính năng + Giao diện (bảo mật)
Người triển khai: Claude (chủ dự án chốt Q6, 2026-12-05)
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-he-thong.md` (mục 4, **5.2**, 10), `docs/Ke-hoach-dang-nhap.md` (3.3 mật khẩu và khoá tạm, 3.4 luồng đăng nhập), phiếu HT-01, mã HT-01 / HT-03.

## Bối cảnh
Ngưỡng khoá đăng nhập đang cố định trong lõi (`LockoutPolicy.Default` = 5 lần / 15 phút, truyền vào `AuthenticationService` lúc dựng); thời gian tự đăng xuất
cố định `AdminSession.DefaultIdleTimeout` = 30 phút. Phiếu này cho quản trị đổi hai chính sách trên tab **Bảo mật**, lưu `system_info` khoá `settings.security`.
Chạm đăng nhập / khoá tài khoản / phiên ⇒ đề xuất Claude làm (quy tắc chung), Codex review.

## Yêu cầu / tiêu chí nghiệm thu
1. Lõi `Core/Settings`: `SecurityPolicy(int IdleTimeoutMinutes, int LockoutThreshold, int LockoutMinutes)` + `Default` (30, 5, 15); `SecurityPolicyRules`
   (5–480, 3–10, 1–120); `ToLockoutPolicy()`; state thêm `Versioned<SecurityPolicy> Security`; `SaveSecurityAsync` (quyền `system.manage`, revision, nhật ký
   `settings_security_updated` chi tiết "giá trị cũ → mới").
2. Kho: khoá `settings.security`; JSON hỏng / ngoài khoảng ⇒ `Default` (an toàn) + cảnh báo log.
3. `AuthenticationService` nhận nguồn chính sách `Func<LockoutPolicy>` (giữ tương thích nơi gọi cũ), **đọc mỗi lần đăng nhập sai**; nguồn ném lỗi / trả null ⇒
   `LockoutPolicy.Default`. Không đổi `lockout_end` của tài khoản đang bị khoá; ngưỡng mới áp từ lần sai kế tiếp.
4. Nối: `DemoEnvironment` dựng `SystemSettingsCatalog` **trước** identity; `DemoIdentity`, `ServerConsoleAuthService` nhận nguồn chính sách.
   Chưa nạp xong cấu hình ⇒ mặc định.
5. Giao diện: `Pages/SystemSecurityPanel.cs` (thay chữ "sẽ làm" ở tab 2): mục "Phiên đăng nhập" (tự đăng xuất sau N phút không thao tác), mục "Khoá đăng nhập"
   (khoá sau N lần sai liên tiếp, trong N phút); `NumericUpDown` theo khoảng lõi; Lưu / Hoàn tác như tab Đơn vị sử dụng; ghi chú "Áp dụng ngay cho phiên đang mở;
   khoá áp từ lần nhập sai kế tiếp".
6. `MainForm` / `AdminSession`: khi `Settings.Version` đổi (và lúc khởi động) đặt `AdminSession.IdleTimeout` theo chính sách; `InactivityMonitor` tính lại ngay;
   thông báo tự đăng xuất (`Login_AutoLoggedOut`) dùng số phút mới.
7. Resx VI + EN; xoá khoá `System_SecurityPlanned` khi hết dùng.

## Được sửa — CHỈ các tệp này (dự kiến; cần thêm thì báo)
- Core: `Settings/Model/SystemSettings.cs`, `Settings/Model/SecurityPolicyRules.cs` (mới), `Settings/UseCases/SystemSettingsService.cs`,
  `Directory/UseCases/AuthenticationService.cs`.
- Infrastructure: `Settings/EfSystemSettingsStore.cs`.
- Server: `Settings/SystemSettingsCatalog.cs`, `Settings/MemorySystemSettingsStore.cs`, `Demo/DemoEnvironment.cs`, `Demo/DemoIdentity.cs`,
  `Identity/ServerConsoleAuthService.cs`, `Program.cs`.
- Server.Ui: `Data/SystemSettings.cs`, `Pages/SystemPage.cs`, `Pages/SystemSecurityPanel.cs` (mới), `Localization/SystemFormat.cs`, `Shell/MainForm.cs`,
  `Security/AdminSession.cs`, `Security/InactivityMonitor.cs`, `Resources/Strings.resx`, `Resources/Strings.en-US.resx`.
- Test: `tests/CmsAlarmNext.Core.Tests/SystemSettingsServiceTests.cs`, `AuthenticationServiceTests.cs`; `tests/CmsAlarmNext.Infrastructure.Tests/SystemSettingsStoreTests.cs`;
  `tests/CmsAlarmNext.Server.Ui.Tests/SystemSecurityPanelTests.cs` (mới).
- `docs/tasks/HT-02-bao-mat-phien.md`.

## Không được
- Cho tắt tự đăng xuất; nới khoảng giá trị ngoài mục 5.2 kế hoạch; đổi chính sách mật khẩu.
- Mở khoá / sửa `lockout_end` hàng loạt khi đổi chính sách.
- Chạy test tích hợp PostgreSQL khi chưa được phép; commit / push khi chủ dự án chưa yêu cầu.

## Bẫy liên quan
- Fail-closed: lỗi đọc chính sách ⇒ mặc định an toàn, không "không khoá".
- `AdminSession.IdleTimeout` đổi từ luồng nền ⇒ đặt trên luồng giao diện (poll của trang / MainForm), không từ callback của catalog.
- Gotcha 5, 6; `TreatWarningsAsErrors`.

## Tự kiểm
- Build / test toàn solution với `--artifacts-path`; test: ngưỡng mới có hiệu lực ở lần sai kế tiếp; tài khoản đang khoá giữ nguyên `lockout_end`; nguồn chính sách ném ⇒ mặc định;
  lưu tab ⇒ `AdminSession.IdleTimeout` đổi ngay; khoảng giá trị biên; ảnh `ht02-security-{vi,en}-{1024,1280}.png`.

## Kết quả — người triển khai ghi
- Tệp đã sửa:
- Đã kiểm / kết quả:
- Chưa kiểm / lý do:

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
