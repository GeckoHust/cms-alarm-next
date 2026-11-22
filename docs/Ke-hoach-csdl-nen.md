# Kế hoạch — CSDL nền PostgreSQL (G1-A1 rút gọn)

> Ngày: 2026-11-21 · Người lập: Claude · Trạng thái: **chủ dự án duyệt 2026-11-21** ("Duyệt, dùng cmsnext")
> Liên quan: lộ trình mục 6 (G1-A1), ADR 0003 (chỉ PostgreSQL), `Cau-truc-Server-chi-tiet.md` (D2, D4, D7).

## 1. Mục tiêu và phạm vi

Có module kết nối PostgreSQL dùng lại được cho Server: `CmsDbContext`, cấu hình kết nối, migration đầu, kiểm sức khoẻ CSDL; thẻ "CSDL" ở
Tổng quan hiện trạng thái thật khi chạy với `--db=…`.

**Khác G1-A1 trong lộ trình** (repo hiện chưa có host ASP.NET, Core, ArchitectureTests): **chưa làm** `/health/ready`, Serilog, ArchitectureTests —
làm cùng kế hoạch Server hai chế độ. Bảng nghiệp vụ (thiết bị, vùng…) thuộc G1-A2.

## 2. Quyết định

| Việc | Chốt |
|---|---|
| CSDL lược đồ mới | `cmsnext` (trống, tạo mới). `cmsalarm_next` giữ là bản sao lược đồ cũ, chỉ đọc — không trộn |
| CSDL test tích hợp | `cmsnext_test_a` (D5 cho phép) |
| Máy chủ | PostgreSQL 18.6 `localhost:5432` (service `postgresql_vms`, VMS cũng dùng) — test **không** tắt service |
| Mật khẩu | Không nằm trong chuỗi kết nối / repo: Npgsql lấy từ pgpass hoặc `PGPASSWORD`. Mã hoá mật khẩu khi cài: việc của bộ cài. **Bổ sung 2026-11-22 (DB-01):** thêm tệp `dbconfig.json` như VMS.Server — mật khẩu mã hoá DPAPI theo máy, nhập qua hộp Cấu hình CSDL; `--db=` vẫn cấm mật khẩu (phiếu `tasks/DB-01-cau-hinh-ket-noi-csdl.md`) |
| Gói | `Microsoft.EntityFrameworkCore` 10.0.14 (2026-10-25), `Npgsql.EntityFrameworkCore.PostgreSQL` 10.0.3 (2026-07-10), `Microsoft.EntityFrameworkCore.Design` 10.0.14, công cụ cục bộ `dotnet-ef` 10.0.14 |
| Đặt tên | Bảng / cột `snake_case` chữ thường, thời gian `timestamptz` (UTC) |

## 3. Thiết kế

- `src/Server/CmsAlarmNext.Infrastructure/` (net10.0, không WinForms):
  - `Database/DatabaseOptions.cs` — chuỗi kết nối, timeout kết nối / lệnh, pool tối đa nhỏ (máy nhỏ, D7); kiểm hợp lệ: phải có `Database`,
    **từ chối** `monitoringdb` (CSDL CMS cũ) và `cmsalarm_next` (bản sao chỉ đọc), từ chối chuỗi có `Password` (fail-closed: buộc dùng pgpass / biến môi trường).
  - `Database/CmsDbContext.cs` + `Database/SystemInfo.cs` (bảng `system_info`: khoá, giá trị, `updated_at`).
  - `Database/DatabaseServiceCollectionExtensions.cs` — `AddCmsDatabase(IServiceCollection, DatabaseOptions)` (DbContext pool / factory).
  - `Database/DatabaseHealthCheck.cs` — mở kết nối, `SELECT 1`, đếm migration chưa chạy ⇒ Tốt / Cảnh báo (còn migration chưa chạy) /
    Lỗi (không kết nối được) / Chưa rõ (hết giờ, huỷ). Có timeout; không ném lỗi ra ngoài.
  - `Database/DatabaseMigrator.cs` — chạy migration (dùng cho công cụ / test; bản cài thật chạy qua bộ cài).
  - `Migrations/<thời điểm>_Initial.cs` sinh bằng `dotnet ef`; ghi thêm hàng `schema_created_at` vào `system_info`.
- `CmsAlarmNext.Server` (exe): tham số `--db="Host=localhost;Database=cmsnext;Username=postgres"` ⇒ thẻ CSDL ở Tổng quan đọc từ
  `DatabaseHealthCheck` (kiểm trên luồng nền mỗi 10 s, giao diện chỉ đọc kết quả đệm — `IServerStatusSource` phải trả ngay). Không có tham số ⇒ như cũ.
- `.config/dotnet-tools.json` — `dotnet-ef` 10.0.14 (công cụ cục bộ, `dotnet tool restore`).

## 4. Kiểm thử

- Unit: `DatabaseOptions` (thiếu Database, CSDL bị cấm, có Password ⇒ từ chối; timeout / pool đặt đúng); ánh xạ kết quả health.
- Tích hợp (`tests/CmsAlarmNext.Infrastructure.Tests`, chạy khi đặt `CMSNEXT_TEST_DB`, vd `Host=localhost;Database=cmsnext_test_a;Username=postgres`):
  migration chạy trên CSDL trống, chạy lần hai không lỗi; bảng `system_info` đúng tên `snake_case`; health = Tốt; sai cổng ⇒ Lỗi; CSDL chưa migrate ⇒ Cảnh báo.
- `dotnet build` + `dotnet test` xanh.
- Không kiểm được: PostgreSQL bị tắt thật (không tắt service dùng chung với VMS — thay bằng sai cổng), máy chủ CSDL ở máy khác.

## 5. Tệp dự kiến

Mới: `src/Server/CmsAlarmNext.Infrastructure/**`, `tests/CmsAlarmNext.Infrastructure.Tests/**`, `.config/dotnet-tools.json`, tài liệu này.
Sửa: `CmsAlarmNext.sln`, `Directory.Packages.props`, `src/Server/CmsAlarmNext.Server/{CmsAlarmNext.Server.csproj, Program.cs, Demo/DemoEnvironment.cs, Demo/DemoServerStatusSource.cs, Demo/README.md}`.
Thao tác CSDL (đã được duyệt): tạo `cmsnext`, `cmsnext_test_a`; chạy migration vào hai CSDL này.

## 6. Kết quả (2026-11-21, Claude triển khai, chưa commit)

**Đã làm:**
- `src/Server/CmsAlarmNext.Infrastructure/` (net10.0): `Database/DatabaseOptions.cs` (từ chối thiếu Database, CSDL `monitoringdb` / `cmsalarm_next` /
  hệ thống, chuỗi có `Password`; timeout kết nối 5 s, lệnh 30 s, pool tối đa 20), `Database/CmsDbContext.cs` (+ `SystemInfo`),
  `Database/DatabaseServiceCollectionExtensions.cs` (`AddCmsDatabase`, thử lại lỗi tạm 3 lần có backoff, bảng lịch sử `__ef_migrations_history`,
  factory cho `dotnet ef` đọc `CMSNEXT_DB`), `Database/DatabaseHealthCheck.cs` (+ `DatabaseMigrator`), `Migrations/…_Initial` (Up / Down).
- `src/Server/CmsAlarmNext.Server/Database/DatabaseStatusMonitor.cs`: kiểm mỗi 10 s trên luồng nền, giao diện đọc kết quả đệm; chưa kiểm ⇒ chưa rõ;
  chỉ ghi log khi trạng thái đổi sang không tốt. `Program.cs`: tham số `--db="Host=localhost;Database=cmsnext;Username=postgres"` ⇒ thẻ CSDL ở Tổng quan
  hiện trạng thái thật; cấu hình sai ⇒ báo và thoát.
- Gói: EF Core / Relational / Design 10.0.14, Npgsql EF 10.0.3 (ghim Relational 10.0.14 vì Npgsql EF chỉ đòi ≥ 10.0.4 — tránh hai bản lệch);
  công cụ cục bộ `dotnet-ef` 10.0.14 ở `dotnet-tools.json` (gốc repo — SDK 10 đặt ở đây, không phải `.config/`).
- CSDL (đã duyệt): tạo `cmsnext`, `cmsnext_test_a` (UTF8); `dotnet ef database update` vào `cmsnext` ⇒ có `system_info` + `__ef_migrations_history`.
  `cmsnext` **chưa có** hàng `schema_created_at` (hàng này do `DatabaseMigrator` ghi; `dotnet ef` không ghi) — bổ sung khi có lệnh migrate của Server / bộ cài.

**Kiểm:** build xanh (cảnh báo là lỗi); `dotnet test`: Infrastructure 11/11, Server.Ui 101/101. Tích hợp đã chạy thật trên `cmsnext_test_a`
(`CMSNEXT_TEST_DB`): CSDL trống ⇒ Cảnh báo (còn migration), migrate ⇒ đúng danh sách, chạy lần hai không làm gì, sau đó Tốt; bảng `snake_case`;
`updated_at` đọc ra UTC. Không cần CSDL: sai cổng ⇒ Lỗi; bị huỷ ⇒ Chưa rõ; cấu hình bị cấm ⇒ từ chối.

**Chưa kiểm / để sau:**
- Chưa F5 xem thẻ CSDL với `--db` (chủ dự án xem). PostgreSQL bị tắt thật — không thử (service dùng chung với VMS), thay bằng sai cổng.
- `/health/ready`, Serilog, ArchitectureTests, lệnh migrate trong Server / bộ cài (sao lưu trước khi migrate) — cùng kế hoạch hai chế độ / bộ cài.
- Test tích hợp **xoá sạch schema public** của CSDL thử (chỉ nhận tên `cmsnext_test_*`).
- Mục 3 dự kiến tách `SystemInfo.cs`, `DatabaseMigrator.cs` riêng — thực tế gộp vào `CmsDbContext.cs`, `DatabaseHealthCheck.cs`.
