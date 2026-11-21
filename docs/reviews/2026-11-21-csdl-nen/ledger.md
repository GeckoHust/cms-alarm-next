# Ledger — CSDL nền PostgreSQL (G1-A1 rút gọn)

Vòng 1: Codex chạy qua CLI (`codex exec`, sandbox workspace-write) theo yêu cầu chủ dự án 2026-11-21; trước / sau khi chạy đã so mã băm 113 tệp
nguồn — Codex chỉ tạo `codex-v1.md`, không sửa tệp nào khác. Claude xác minh trên code thật 2026-11-21.

| Mã | Mức | Tóm tắt | Kết luận | Xử lý | Bằng chứng/lý do | Chủ dự án duyệt |
|---|---|---|---|---|---|---|
| C1.1 | P2 (hiếm) | Hai `DatabaseMigrator.MigrateAsync` chạy gần nhau cùng thêm `schema_created_at` → một bên lỗi khoá chính dù lược đồ đã cập nhật | Đúng | Sửa (rẻ) | `DatabaseHealthCheck.cs` `MigrateAsync`: `AnyAsync` rồi `Add` + `SaveChangesAsync` là hai bước, ngoài khoá migration của EF. Hiện chỉ test / dev gọi migrator, nhưng bộ cài + Server khởi động cùng lúc về sau là kịch bản thật. Sửa: một câu `INSERT … ON CONFLICT (key) DO NOTHING` tham số hoá (`ExecuteSqlAsync`). Thêm test tích hợp hai migrator đồng thời trên `cmsnext_test_a` (máy dev) | Duyệt 2026-11-21 — **đã sửa** |
| Q1 | P2 (hiếm) | `CheckAsync` chỉ bắt một số nhóm ngoại lệ; ngoại lệ khác thoát ra | Một phần | Sửa (rẻ) | Đúng là ngoại lệ ngoài nhóm thoát khỏi `CheckAsync`; `DatabaseStatusMonitor.RunAsync` ghi log nhưng **giữ nguyên `_current`** → nếu lần trước "Tốt", thẻ CSDL tiếp tục hiện Tốt dù lần kiểm này không biết kết quả (trái nguyên tắc "không rõ ≠ tốt"). Cấu hình `MinPoolSize` > `MaxPoolSize` (sau khi kẹp về 20) là một đường gây `ArgumentException` lúc mở kết nối — lỗi cấu hình, phát hiện được sớm. Sửa: (1) monitor đặt **Chưa rõ** khi lần kiểm ném ngoại lệ bất ngờ (vẫn ghi log); (2) `DatabaseOptions.Create` từ chối `MinPoolSize` > `MaxPoolSize`. Không thêm `catch (Exception)` tổng trong `CheckAsync` (để lỗi lạ hiện rõ qua log của nơi gọi). Test unit cho cả hai | Duyệt 2026-11-21 — **đã sửa** |
| Q2 | P3 | Chưa có test Start/Dispose trong lúc đang kiểm, timeout ở bước lấy migration | Đúng (thiếu test) | Để sau | Cần môi trường mạng có độ trễ / máy chủ treo (không giả được bằng cổng đóng — bị từ chối ngay). Làm cùng đợt host hai chế độ (`/health/ready`, tắt service có kiểm soát). Ghi vào kế hoạch mục 6 "chưa kiểm" | Duyệt 2026-11-21 (để sau) |

## Bản sửa sau vòng 1 (Claude, 2026-11-21, chưa commit)

- **C1.1:** `DatabaseMigrator.MigrateAsync` (`Database/DatabaseHealthCheck.cs`) thay `AnyAsync` + `Add` bằng một câu
  `INSERT … ON CONFLICT (key) DO NOTHING` tham số hoá (`ExecuteSqlAsync`). Test `Concurrent_migrators_do_not_fail_on_schema_created_at`:
  lược đồ đã migrate, xoá hàng metadata, 8 migrator chạy đồng thời ⇒ không lỗi, đúng 1 hàng. Chạy thật trên `cmsnext_test_a`: đạt.
  Chưa chạy lại test này trên code cũ để chứng minh nó bắt được lỗi (tranh chấp không chắc tái hiện mỗi lần).
- **Q1:** `DatabaseStatusMonitor.CheckOnceAsync` bắt lỗi bất ngờ (trừ huỷ khi dừng) ⇒ trạng thái **Chưa rõ** + ghi log có CSDL / máy chủ;
  thêm hàm khởi tạo nội bộ nhận hàm kiểm (để test). `DatabaseOptions.Create` từ chối `MinPoolSize` > `MaxPoolSize`.
  Test: `Unexpected_error_after_healthy_turns_status_unknown_not_stale_ok`; thêm trường hợp `Minimum Pool Size=50` vào test cấu hình bị từ chối.
- Kiểm: `dotnet build` xanh; `dotnet test` Infrastructure 13/13, Server.Ui 102/102 (có tích hợp `cmsnext_test_a`, `cmsalarm_next`).

