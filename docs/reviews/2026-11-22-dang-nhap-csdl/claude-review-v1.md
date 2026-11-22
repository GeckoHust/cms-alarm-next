# Review vòng 1 (Claude tự rà) — DN-01 Đăng nhập + DB-01 Cấu hình CSDL — 2026-11-22

Người review: **Claude** (tự rà trước khi Codex review; mã `S1.x`, tách khỏi mục Codex `C1.x`).
Phạm vi và mốc đã xem: `git diff 670e369 4e48d31`, theo 9 điểm cần soi trong `scope.md`.
Kết luận: **1 P1, 3 P2, 1 P3** — chưa đủ điều kiện dừng (còn P1). Đề xuất xử lý ở `ledger.md`, chờ chủ dự án duyệt.

### S1.1 [P1] Mật khẩu đã lưu bị gửi tới máy chủ khác khi đổi máy chủ / tài khoản mà để trống ô mật khẩu
- Vị trí: `src/Server/CmsAlarmNext.Server/Database/DatabaseSetupService.cs:103-107` (`ToSettings`) — dùng cho Kiểm tra kết nối, Cập nhật lược đồ, Lưu.
- Kịch bản: hộp Cấu hình CSDL → đổi Máy chủ sang máy do người khác dựng (PostgreSQL giả yêu cầu xác thực dạng mật khẩu thô), để trống Mật khẩu
  ("giữ mật khẩu đã lưu") → bấm Kiểm tra kết nối → `ToSettings` lấy mật khẩu đã lưu (tài khoản `postgres`, dùng chung với VMS) → Npgsql gửi mật khẩu thô
  cho máy kia. Hộp này mở **không cần đăng nhập** khi CSDL không ở trạng thái Tốt (S1.4) ⇒ người ngồi trước máy chủ lấy được mật khẩu quản trị PostgreSQL.
  "Lưu" với máy chủ khác + ô trống cũng ghi mật khẩu cũ kèm máy chủ mới ⇒ mỗi lần khởi động gửi tiếp.
- Bằng chứng: dòng 106 `string.IsNullOrEmpty(input.NewPassword) ? DatabaseConfigFile.Load(ConfigPath).Settings?.Password : …` không so máy chủ / cổng /
  tài khoản. `Npgsql.dll` 10.0.3 có `AuthenticateCleartext`, `AuthenticateMD5` (đáp ứng khi máy chủ yêu cầu); `RequireAuth` mặc định cho phép mọi cách.
- Khả năng: hiếm (cần ngồi trước máy chủ + chủ ý), nhưng hậu quả là lộ mật khẩu quản trị CSDL dùng chung với VMS.
- Đề xuất: chỉ giữ mật khẩu đã lưu khi Máy chủ, Cổng, Tài khoản **không đổi** so với tệp (đổi tên CSDL vẫn giữ được); đổi một trong ba mà để trống ⇒ báo
  "Đổi máy chủ / cổng / tài khoản thì phải nhập lại mật khẩu", không kết nối, không lưu. Sửa chữ gợi ý dưới ô mật khẩu cho đúng. Test cho cả ba thao tác.

### S1.2 [P2] Tên đăng nhập gõ sai (có thể là mật khẩu gõ nhầm ô) hiện nguyên văn ở trang Nhật ký — xem không cần đăng nhập
- Vị trí: `src/Server/CmsAlarmNext.Core/Directory/UseCases/AuthenticationService.cs:172` (ghi `actor_login` = tên đã chuẩn hoá khi không có tài khoản),
  `src/Server/CmsAlarmNext.Server/Identity/ServerConsoleAuthService.cs:171` (đẩy sang feed), `Pages/LogPage.cs` tab Nhật ký thao tác (không qua `AdminGate`).
- Kịch bản: người trực gõ mật khẩu vào ô Tên đăng nhập rồi Enter → "Sai tên đăng nhập hoặc mật khẩu" → mật khẩu (chữ thường hoá) nằm trong `audit_log.actor_login`
  và hiện ở cột Người dùng của trang Nhật ký cho bất kỳ ai đứng trước máy chủ.
- Khả năng: thỉnh thoảng (lỗi gõ quen thuộc; scope điểm 9 đã nêu).
- Đề xuất: với tài khoản không tồn tại, chỉ ghi dạng che (2 ký tự đầu + "…" + độ dài), cả CSDL lẫn trang Nhật ký; tài khoản có thật giữ nguyên tên.
  Vẫn đủ để nhận ra dò mật khẩu hàng loạt.

### S1.3 [P2] "Cập nhật lược đồ" chạy được vào CSDL của ứng dụng khác trên PostgreSQL dùng chung (vd CSDL `vms` của VMS)
- Vị trí: `src/Server/CmsAlarmNext.Infrastructure/Database/DatabaseHealthCheck.cs:95-108` (`DatabaseMigrator`), `DatabaseOptions.ForbiddenDatabases`
  (không có CSDL của VMS), hộp Cấu hình CSDL.
- Kịch bản: người quen cấu hình VMS gõ CSDL `vms` → Kiểm tra: "Còn 2 bản cập nhật lược đồ" (vì chưa có `__ef_migrations_history`) → Cập nhật lược đồ ⇒
  EF tạo `__ef_migrations_history`, `system_info`, `users`, `roles`, `audit_log`… **trong CSDL đang chạy của VMS**; trùng tên bảng thì lỗi giữa chừng.
  PostgreSQL máy dự án dùng chung với VMS (`postgresql_vms`), máy khách cũng sẽ vậy.
- Khả năng: hiếm (gõ nhầm tên CSDL), hậu quả: ghi bảng lạ vào CSDL sản xuất của sản phẩm khác.
- Đề xuất: `DatabaseMigrator` từ chối khi CSDL **chưa có** lịch sử migration của CMS mà schema `public` **đã có bảng** (CSDL của ứng dụng khác); Kiểm tra kết nối
  báo riêng "CSDL đã có bảng của ứng dụng khác — chọn CSDL riêng cho CMS Alarm Next" và không bật nút Cập nhật lược đồ. CSDL trống hoặc đã là của CMS: như cũ.
  Không thêm `vms` vào danh sách cấm (tên CSDL VMS ở khách có thể khác) — kiểm theo nội dung thì bắt được mọi trường hợp.

### S1.4 [P2] Hộp Cấu hình CSDL mở không cần đăng nhập cả khi CSDL "Chưa rõ" / "Cảnh báo" (không chỉ khi hỏng)
- Vị trí: `src/Server/CmsAlarmNext.Server.Ui/Pages/OverviewPage.cs:225` — chỉ đòi đăng nhập khi trạng thái là Tốt.
- Kịch bản: vài giây đầu sau khởi động (lần kiểm đầu chưa xong ⇒ Chưa rõ) hoặc khi kiểm bị hết giờ thoáng qua, CSDL vẫn đăng nhập được nhưng hộp mở không cần
  đăng nhập ⇒ người trước máy chủ trỏ Server sang CSDL khác (của họ) rồi khởi động lại ⇒ đăng nhập bằng tài khoản họ tạo. Sau khi sửa S1.1 họ không lấy được
  mật khẩu thật, nhưng vẫn đổi được nơi Server đọc dữ liệu.
- Khả năng: hiếm (cần ngồi trước máy chủ đúng lúc). VMS.Server cũng mở không cần đăng nhập khi mất kết nối (thiết kế đã duyệt "như VMS").
- Đánh đổi: đòi đăng nhập cả khi Chưa rõ ⇒ CSDL ở máy khác bị tắt (kết nối hết giờ ⇒ luôn Chưa rõ) thì không ai mở được hộp để sửa, phải xoá tệp cấu hình bằng tay.
- Đề xuất: **Không sửa vòng này** (giữ như VMS, đã ghi rủi ro); xem lại cùng bộ cài (quyền thư mục `%ProgramData%`, chạy quyền quản trị) hoặc theo ý kiến Codex.

### S1.5 [P3] Băm giả cho tài khoản không tồn tại được tạo lười ⇒ lần đầu sau khởi động chậm gấp đôi
- Vị trí: `AuthenticationService.cs:67`, `171`. Lần đăng nhập sai tên đầu tiên tốn băm + kiểm (~2×), các lần sau như sai mật khẩu ⇒ chỉ một lần đo được
  "tên không tồn tại". Đề xuất: **Không sửa — hiếm**, chỉ một lần mỗi phiên chạy, giao diện cục bộ.

## Kiểm chứng đã chạy / chưa kiểm
- Đọc diff `670e369..4e48d31`; đối chiếu dòng nêu trên; tìm chuỗi `AuthenticateCleartext`, `AuthenticateMD5`, `RequireAuth` trong `Npgsql.dll` 10.0.3 (gói NuGet cục bộ).
- Không dựng PostgreSQL giả để bắt mật khẩu thật (S1.1) — kết luận dựa trên code + khả năng của Npgsql.
- Không chạy migration vào CSDL khác (S1.3) — không đụng CSDL của VMS.

## Câu hỏi
- S1.4: chấp nhận rủi ro như VMS, hay muốn chặt hơn (vd đòi quyền quản trị Windows khi mở hộp lúc CSDL không Tốt)?
