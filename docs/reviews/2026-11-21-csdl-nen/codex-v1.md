# Review vòng 1 — CSDL nền PostgreSQL (G1-A1 rút gọn) — 2026-11-21

Phạm vi và mốc đã xem: HEAD `af081b4`, mã triển khai đang untracked, đúng mốc trong `scope.md`. Đã đối chiếu kế hoạch `docs/Ke-hoach-csdl-nen.md`, ADR 0003, cấu hình gói/project, toàn bộ `Infrastructure/Database`, migration/snapshot, `DatabaseStatusMonitor`, đường nối `--db` trong Program/Demo và các test liên quan. Không review lại GD-02 hoặc các hạng mục được scope ghi rõ để sau.

Kết luận: **0 P0, 0 P1 mới; 1 P2**. Đủ điều kiện dừng xét riêng ngưỡng P0/P1 của quy trình review. C1.1 cần được Claude xác minh và ghi quyết định xử lý vào ledger; kết quả này không thay thế nghiệm thu PostgreSQL thật và giao diện chưa chạy trong phiên review.

Xác nhận các mục vòng trước: không có; ledger vòng 1 đang trống.

### C1.1 [P2] Hai migrator có thể tranh chấp khi thêm `schema_created_at`

- Vị trí: `src/Server/CmsAlarmNext.Infrastructure/Database/DatabaseHealthCheck.cs:90–101`; khóa chính được cấu hình trong `Database/CmsDbContext.cs` và migration `20261121115758_Initial`.
- Kịch bản: CSDL đã có bảng nhưng chưa có `schema_created_at` (bao gồm trạng thái `cmsnext` sau `dotnet ef` đã ghi ở kế hoạch mục 6). Hai lời gọi `DatabaseMigrator.MigrateAsync` chạy gần nhau; cả hai hoàn thành bước migration rồi cùng đọc `AnyAsync` trước khi bên nào ghi. Cả hai thêm cùng khóa; một bên thành công, bên còn lại nhận lỗi khóa chính từ `SaveChangesAsync`, mặc dù lược đồ đã được cập nhật thành công. Gọi lại sau đó có thể thành công.
- Bằng chứng: kiểm tra tồn tại ở dòng 92 và INSERT ở dòng 101 là hai thao tác riêng; không có upsert hoặc xử lý xung đột khóa. Phần này nằm **sau** lời gọi EF `MigrateAsync` ở dòng 90, nên không được bảo vệ bởi khóa bên trong lời gọi migration. Khóa chính `pk_system_info` chỉ cho một hàng cùng key. Đây là kết luận từ thứ tự thao tác trong mã, chưa chạy tái hiện với DB thật. Test hiện có chỉ gọi migrator tuần tự hai lần.
- Khả năng xảy ra: **hiếm** — cần hai tiến trình/lời gọi khởi tạo metadata đồng thời; không xảy ra trong đường kiểm sức khỏe thông thường. Không mất dữ liệu; một lời gọi thất bại và có thể chạy lại, vì vậy xếp P2.
- Đề xuất: sửa nhỏ bằng thao tác chèn nguyên tử có tham số `ON CONFLICT (key) DO NOTHING`, giữ giá trị đã tồn tại. Khi được phép chạy DB thử, bổ sung test hai migrator đồng thời trên schema đã migrate nhưng chưa có hàng metadata. Không cần mở rộng sang cơ chế khóa toàn bộ ứng dụng.
- Bằng chứng mới nếu nêu lại mục cũ: không áp dụng.

## Kiểm chứng đã chạy / chưa kiểm

Đã chạy trong phiên này:

| Lệnh / kiểm tra | Kết quả |
|---|---|
| Kiểm tra sự hiện diện của biến `CMSNEXT_TEST_DB`, không đọc giá trị | Không có; không đặt hoặc thay đổi biến |
| `dotnet build CmsAlarmNext.sln --no-restore` | Thành công, 0 cảnh báo, 0 lỗi |
| `dotnet test tests/CmsAlarmNext.Infrastructure.Tests --no-build --no-restore` | 11 passed, 0 failed; trong đó test tích hợp trả về ngay vì thiếu biến cấu hình, **không phải** đã kiểm PostgreSQL |
| `dotnet test tests/CmsAlarmNext.Server.Ui.Tests --no-build --no-restore --filter FullyQualifiedName~DatabaseStatusMonitorTests` | 5 passed, 0 failed |

Test được chạy chỉ có đường kết nối tới `127.0.0.1:1`; không chạy toàn bộ bộ test UI có test legacy phụ thuộc biến môi trường riêng. Không chạy ứng dụng, `dotnet ef`, script tạo/xóa CSDL hoặc thao tác service. Không đọc mật khẩu/pgpass, không kết nối PostgreSQL thật, không commit. Chỉ tạo báo cáo review, không sửa mã nguồn, kế hoạch hay ledger.

Các điểm đã đối chiếu trên mã:

- CSDL bị cấm được kiểm sau Trim, so sánh không phân biệt hoa thường, rồi chính tên đã chuẩn hóa được đưa lại vào chuỗi kết nối. Password có giá trị bị từ chối; `Endpoint` được ghép từ Host/Port.
- Retry cấu hình tối đa 3 lần; đường health tạo context với retry tắt. Hủy được ánh xạ Unknown; Npgsql có inner timeout trực tiếp được ánh xạ Unknown; PostgresException không thuộc nhánh timeout sẽ vào nhánh Unhealthy.
- Giao diện lấy record qua `Volatile.Read`; monitor ghi record mới bằng `Volatile.Write`. Đường sử dụng hiện tại khởi động một vòng nền, không gọi CheckOnce từ UI. Vòng nền bắt lỗi của lần kiểm; Dispose yêu cầu hủy và chỉ chờ tối đa 2 giây.
- Migration có Up/Down; bảng/cột đúng snake_case, khóa chính và `timestamptz` khớp model/snapshot. Infrastructure không tham chiếu giao diện; EF/Relational cùng 10.0.14, Design có PrivateAssets=all. Build xác nhận biên dịch, không chứng minh mọi đường runtime của provider.

Chưa kiểm trong phiên này: chạy migration/Down/idempotency trên PostgreSQL; tranh chấp C1.1; SQLSTATE sai mật khẩu/không tồn tại CSDL; timeout mạng/SSL, thời gian hủy truy vấn thực tế và shutdown khi đang chờ DB; gói phát hành; F5 thẻ CSDL. Không dùng kết quả tích hợp do Claude ghi trong scope làm bằng chứng đã tự chạy. Không chạy `build.ps1 -ChecksOnly` vì phiên này chỉ cho phép lệnh thực thi build/test bằng dotnet.

## Câu hỏi

- `DatabaseHealthCheck.CheckAsync` chỉ bắt các nhóm ngoại lệ ở dòng 59–74, trong khi hợp đồng ghi “không ném lỗi”. Ngoại lệ cấu hình/I/O ngoài các nhóm này, nếu phát sinh trong provider, sẽ thoát ra; monitor chỉ ghi log và giữ nguyên `_current`. Cần bổ sung kiểm chứng không dùng DB thật cho cấu hình thiếu Host, MinPoolSize lớn hơn MaxPoolSize sau khi kẹp, và lỗi đọc tệp xác thực/chứng chỉ: loại ngoại lệ thực tế là gì, và có cần cập nhật Unknown thay vì giữ kết quả cũ? Chưa có tái hiện đủ để nâng thành finding trong vòng này.
- Test hiện tại chưa bao phủ Start/Dispose trong lúc kiểm và timeout trong bước lấy migration. Các trường hợp này nên được kiểm trong đợt thử môi trường được phép; các test xanh ở trên chưa xác nhận giới hạn 8 giây trong mọi tình huống mạng.
