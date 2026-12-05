# Review vòng 1 — HT-01 trang Hệ thống (Codex triển khai) — 2026-12-05

Người review: **Claude**. Mã mục `S1.x` (Claude rà, theo `docs/reviews/README.md`).

Phạm vi và mốc đã xem: `main` `9c1e51a` + thay đổi chưa commit của Codex theo `scope.md` — đọc toàn bộ 14 tệp mới, diff 9 tệp sửa, resx, 18 ảnh harness.

Kết luận: **0 P0, 0 P1, 0 P2, 3 P3**. Đạt tiêu chí phiếu HT-01 (trừ phần chưa kiểm ghi dưới). Đủ điều kiện dừng review sau khi chủ dự án quyết các mục P3.

## Đã đối chiếu, đúng

- Phạm vi: `git status` chỉ chạm tệp mục "Được sửa" + phiếu; không đụng `AuthenticationService` / `AdminSession` / `InactivityMonitor`, không migration, không gói mới.
- Lõi: quyền `system.manage` kiểm trong `CatalogService.RunAsync` (fail-closed, thiếu quyền ⇒ không gọi kho); chưa nạp ⇒ `SourceUnavailable`; chuẩn hoá → trả **mọi** lỗi
  luật → revision khác ⇒ `Conflict` → không đổi ⇒ thành công không ghi → lưu `Revision + 1`; nhật ký `settings_organization_updated`, chi tiết chỉ có tên đơn vị.
- Kho PostgreSQL: SQL nội suy tham số hoá (`FromSqlInterpolated` / `ExecuteSqlInterpolatedAsync`), `SELECT … FOR UPDATE` + kiểm revision, `INSERT … ON CONFLICT DO NOTHING`
  (0 dòng ⇒ `Conflict`), `AddConsoleAudit` cùng giao dịch; JSON hỏng / thiếu trường / sai luật ⇒ mặc định revision 0 + cảnh báo, lưu đè được; DTO `public`, không lồng,
  `[JsonPropertyName]`. Độ dài JSON tối đa ≈ 3.860 ký tự kể cả khi mọi ký tự bị thoát `\uXXXX` (630 ký tự × 6) ⇒ không chạm giới hạn 4.000.
  Tên cột khớp `CmsDbContext` (`key`, `value`, `updated_at`).
- Server: kho bộ nhớ cùng ngữ nghĩa revision; `SystemSettingsCatalog` nạp nền bằng `CatalogLoader`, ghi qua thread pool, kho bộ nhớ nạp đồng bộ như `AlarmCatalogs`;
  `DemoEnvironment.Dispose` chờ ≤ 5 s; `Program.cs` dùng kho CSDL khi có `databaseOptions`, cảnh báo của kho đi vào log.
- Giao diện: khoá xem (chưa đăng nhập / thiếu quyền) xoá ô và ẩn form, ảnh `*-locked.png` không lộ dữ liệu; Lưu gửi revision lúc nạp vào form; `Version` đổi khi
  đang sửa thì giữ ô; xung đột ⇒ đọc lại + báo; lỗi hạ tầng ⇒ đọc lại, `Errors.Report` một lần, phân biệt đọc lại được / không; đăng xuất trong lúc lưu không đổ dữ liệu lại.
- Chữ: 1.354 khoá ở cả hai resx, BOM UTF-8; `Planned_System` đã xoá; tệp mới CRLF.
- Ảnh VI / EN ở 1024 và 1280 px: không cắt chữ, tab "sẽ làm" đúng chữ.

## Mục phát hiện

### S1.1 [P3] Cấu hình chưa nạp được: form xám, không có dòng giải thích
- Vị trí: `Pages/SystemOrganizationPanel.cs` `UpdateStatus` / `Synchronize`; `SystemPage.Poll`.
- Kịch bản: Server khởi động khi PostgreSQL chưa sẵn sàng (hoặc mất kết nối kéo dài) → `CatalogLoader` thử lại → quản trị mở Hệ thống → bốn ô trống, xám,
  Lưu / Hoàn tác tắt, không có chữ nào cho biết đang chờ nạp / không đọc được.
- Bằng chứng: `canEdit = _loaded && …`; `_status` chỉ hiện `_message` (chỉ đặt sau Lưu); khoá `SystemProblem_SourceUnavailable` đã có nhưng không dùng ở đây.
- Khả năng xảy ra: thỉnh thoảng (CSDL khởi động chậm sau Windows, mất mạng tới máy CSDL). Không mất dữ liệu, không lộ quyền.
- Đề xuất: khi xem được mà `!IsLoaded` ⇒ dòng trạng thái hiện `SystemProblem_SourceUnavailable`. Rẻ (vài dòng); gộp vào HT-03 (cùng sửa trang, thêm tab CSDL)
  hoặc sửa ngay nếu chủ dự án muốn.

### S1.2 [P3] Chữ VI "Không lưu được, đã đọc lại." khẳng định chưa lưu khi kết quả không rõ
- Vị trí: `Strings.resx` `System_WriteFailed` (bản EN đúng ý: "Could not confirm saving; settings have been reloaded.").
- Kịch bản: mất kết nối đúng lúc commit → giao dịch thực ra đã ghi → đọc lại thấy giá trị mới trên form nhưng dòng báo "Không lưu được" ⇒ người dùng tưởng chưa lưu, lưu lại.
- Bằng chứng: chữ lấy theo câu trong phiếu HT-01 (mục "Bẫy" — lỗi của người lập phiếu, không phải của Codex); quy tắc chung "Unknown không coi là thất bại".
- Khả năng xảy ra: hiếm (cần lỗi đúng lúc commit). Form đã hiện giá trị thật nên hậu quả nhỏ.
- Đề xuất: VI "Không xác nhận được việc lưu; đã đọc lại dữ liệu." — một dòng resx.

### S1.3 [P3] Nút Lưu khi tắt vẫn trông như đang bật (kiểu nút có sẵn, ngoài HT-01)
- Vị trí: `Theme/UiTheme.StylePrimary` (dùng chung mọi trang); thấy rõ ở ảnh `ht01-system-*-1024.png` (Lưu nền xanh sáng trong khi Hoàn tác đã mờ).
- Kịch bản: không sửa gì → nút Lưu tắt nhưng vẫn nền xanh nhấn mạnh ⇒ người dùng tưởng còn thay đổi chưa lưu.
- Bằng chứng: `StylePrimary` chỉ đặt màu nền / viền, WinForms nút phẳng tắt giữ nền; có sẵn từ trước (camera `_saveButton` cũng tắt / bật theo `_busy`).
- Khả năng xảy ra: thường, nhưng chỉ là hiển thị. Không thuộc phạm vi HT-01 (cấm sửa `UiTheme`).
- Đề xuất: phiếu giao diện riêng — nút chính khi tắt dùng nền / chữ mờ (`EnabledChanged`). Không chặn HT-01.

## Kiểm chứng đã chạy / chưa kiểm

Claude chạy lại ngoài sandbox của Codex (2026-12-05, `--artifacts-path` riêng trong thư mục tạm, không đặt `CMSNEXT_TEST_DB`):

- `dotnet build CmsAlarmNext.sln` — **0 cảnh báo, 0 lỗi**.
- `dotnet test CmsAlarmNext.sln --no-build --blame-hang-timeout 5m` — **đạt hết**: MapView 78, Core 598, Infrastructure 285, DeviceGateway 63, **Server.Ui 725**
  (1 phút 58 giây). Hai test cũ dựng MainForm hết giờ trong lượt của Codex (`CamerasLayoutTests…`, `LocalizationTests…`) **đạt** ở đây
  ⇒ lỗi do môi trường sandbox của Codex (GDI+ khi vẽ cây bản đồ), không do mã HT-01.
- Đối chiếu: `git status` / `git ls-files --others` đúng phạm vi; resx 1.354 / 1.354 khoá, BOM; `git grep Planned_System` trống; tệp mới CRLF.

Chưa kiểm:
- 5 ca tích hợp PostgreSQL mới (`SystemSettingsStoreTests`) và câu `SELECT … FOR UPDATE` trên PostgreSQL thật — cần chủ dự án cho phép chạy trên `cmsnext_test_a`.
- Cửa sổ thật (F5), DPI 125 / 150 % — ảnh harness vẽ ở 96 DPI.

## Câu hỏi
- Không có.
