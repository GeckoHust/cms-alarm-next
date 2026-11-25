# MAP-02 — Lưu bản đồ vào CSDL: migration `Maps`, nơi lưu bản đồ và ảnh nền — 2026-11-25

Trạng thái: Chờ kiểm tra (chủ dự án giao 2026-11-25; Claude làm xong cùng ngày)
Loại: CSDL
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-ban-do.md` mục 3.1, 3.3, 4, 5; phiếu MAP-01 (Kết quả, "Ghi cho phiếu sau"); mẫu: `EfRuleStore`, `RuleEntities`, `RuleStoreTests`.

## Bối cảnh
MAP-01 chỉ có lõi. Phiếu này thêm bảng và nơi lưu PostgreSQL. Chưa nối vào Server (MAP-04 nối `Program`, `DemoEnvironment` và nơi lưu trong bộ nhớ cho `--no-db`).

## Yêu cầu / tiêu chí nghiệm thu
1. Migration `Maps` (Up + Down): `maps`, `map_images`, `map_items`, `map_icons`. Model và migration khớp nhau (test có sẵn). CHECK khớp giới hạn của lõi.
2. Unique: tên trong cùng site + cha (không phân biệt hoa / thường, NULL coi như nhau); mỗi đối tượng một mục trên một bản đồ; mỗi ảnh nền đúng một bản đồ.
3. Khoá ngoại: kênh CASCADE, camera RESTRICT, site RESTRICT, bản đồ cha RESTRICT, bản đồ đích của liên kết CASCADE, icon tự thêm RESTRICT. Site còn bản đồ ⇒ xoá site báo `SiteNotEmpty`.
4. `EfMapStore`: nguyên khối kèm `audit_log`; sửa / xoá chỉ khi `revision` còn khớp; vi phạm ràng buộc đổi sang lỗi nghiệp vụ; mã lạ (loại bản đồ, loại mục, định dạng ảnh) ⇒ báo lỗi, không đoán.
5. Nạp danh mục **không đọc dữ liệu ảnh nền** (kiểm câu SQL). `EfMapImageStore` tải từng ảnh; ảnh không còn ⇒ null, lỗi hạ tầng ⇒ ném.
6. Đổi / bỏ ảnh, xoá bản đồ ⇒ ảnh cũ mất trong cùng giao dịch, không để ảnh mồ côi. Ảnh 20 MB lưu và đọc lại đúng.
7. Kênh bị xoá ⇒ mục mất; bản nhớ cũ không ghi lại được mục đã mất, và vẫn đổi được tên / thứ tự bản đồ.

## Được sửa — CHỈ các tệp này
- Mới: `Infrastructure/Maps/*`, `Infrastructure/Migrations/*_Maps*.cs`; `tests/CmsAlarmNext.Infrastructure.Tests/MapStoreTests.cs`
- Sửa: `Infrastructure/Database/CmsDbContext.cs`, `Infrastructure/Migrations/CmsDbContextModelSnapshot.cs`; `tests/CmsAlarmNext.Infrastructure.Tests/DatabaseTests.cs` (danh sách bảng, ca Down / Up),
  `CameraStoreTests.cs` (một dòng: tên migration cuối viết cứng — bổ sung khi làm)
- `docs/Ke-hoach-ban-do.md` — trạng thái và chỗ làm rõ; phiếu này — Kết quả và trạng thái.

## Không được
- Sửa ngoài danh sách, kể cả các tệp giao diện đang chờ kiểm tra của phiếu `2026-11-25-mainform-layout` / `2026-11-25-devices-layout` (Codex); thêm gói NuGet; cập nhật lược đồ CSDL dev;
  chạy test PostgreSQL khi chưa được phép; commit khi chưa yêu cầu; push.

## Bẫy liên quan
- Ảnh nền nằm cùng bảng với thông tin ảnh: chỉ cần một truy vấn lấy cả entity là nạp hàng chục MB ⇒ luôn chọn cột.
- `ExecuteUpdate` / `ExecuteDelete` chạy ngay còn `Add` chạy lúc `SaveChanges`: thứ phải có trước (ảnh, icon) cần lưu trước câu cập nhật.
- FK nhiều cột với cột NULL: PostgreSQL không kiểm (MATCH SIMPLE) ⇒ cột của loại khác phải NULL, có CHECK giữ.
- Mảng có phần tử NULL làm `ALL(...)` ra NULL và CHECK cho qua ⇒ kiểm riêng.
- PostgreSQL 18 báo RESTRICT bằng 23001 (`PostgresViolation` đã gộp).
- Tệp sinh bởi `dotnet ef` có BOM, CRLF. Build `--artifacts-path` thư mục tạm; sinh migration trên bản chép.

## Tự kiểm
- `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test CmsAlarmNext.sln`.
- PostgreSQL (`cmsnext_test_a` bị xoá sạch): **hỏi trước khi chạy**.
- Phá thử điều kiện chính, test phải đỏ.

## Kết quả — người triển khai ghi
- Commit: `a9354af`, nhánh `main`. Kiểm riêng bản commit (không có thay đổi giao diện của Codex): build 0 cảnh báo, test 1 284/1 284.
- Tệp đã sửa: đúng danh sách trên. `Infrastructure/Maps`: `MapEntities`, `EfMapStore`, `EfMapImageStore`. Migration `20261125093841_Maps` sinh bằng `dotnet ef` trên bản chép; snapshot chỉ thêm 347 dòng.
  `CameraStoreTests.cs` sửa một dòng (test so tên migration cuối viết cứng `_AlarmRules` → `_Maps`) — không có trong danh sách của kế hoạch, bổ sung vào phiếu khi làm.
- Quyết định nhỏ khi làm:
  - Mục của bản đồ chỉ ghi lại (nguyên khối) khi **có đổi mục**; đổi tên, thứ tự, ảnh thì không. Khác luật cảnh báo (luôn ghi lại bảng con): ghi lại khi không đổi thì đổi tên / xếp thứ tự trên bản nhớ cũ sẽ vấp khoá ngoại của một
    kênh vừa mất không liên quan. Mục đã mất vẫn không hồi sinh được: sửa mục trên bản nhớ cũ thì khoá ngoại chặn.
  - Icon lưu hai cột: `builtin_icon` (tên) hoặc `icon_id` (khoá ngoại RESTRICT). Xoá icon mà nơi khác vừa dùng ⇒ báo "đã đổi ở nơi khác", đọc lại, xoá lại thì gỡ được.
  - Một chỉ mục unique cho mọi loại mục (NULLS NOT DISTINCT) thay cho ba chỉ mục unique từng phần trong kế hoạch.
  - `map_images` có CHECK `byte_length = octet_length(data)`; thông tin ảnh đọc riêng, câu nạp danh mục không có cột `data`.
  - Vi phạm khoá ngoại của mục không chỉ ra được mục nào (PostgreSQL chỉ cho tên ràng buộc) ⇒ lỗi `ObjectNotFound` không kèm đối tượng; đọc lại xong lõi chỉ ra được.
  - Icon hỏng hoặc mã lạ trong CSDL ⇒ danh mục bản đồ **không nạp được** (báo tên icon / mã), không bỏ qua im lặng.
- Đã kiểm / kết quả:
  - Build cả solution 0 cảnh báo; `dotnet test` không CSDL 1 292/1 292 (Core 517, Infrastructure 264, Server.Ui 511), trên cây làm việc **có** thay đổi giao diện chưa commit của Codex (MainForm, Thiết bị).
  - **PostgreSQL** (chủ dự án cho phép 2026-11-25, chỉ `cmsnext_test_a`): Infrastructure 263/264, `EfDeviceStoreIntegrationTests` 6/6. Ca đỏ duy nhất `IdentityIntegrationTests.Migration_creates_identity_tables…` đỏ sẵn từ trước
    (danh sách 7 bảng viết cứng trước DB-02, đã ghi ở LCB-03) — không sửa.
    Gồm: ảnh đúng 20 MB, 2 000 mục có hàng rào, CASCADE khi xoá kênh, hai nơi cùng sửa, quay lui nguyên khối, 34 giá trị ngoài giới hạn, Down / Up.
  - Phá thử 64 chỗ trên bản chép (40 nơi lưu, 24 migration): 61 đỏ ngay; 1 cách phá không biên dịch được (viết lại, đỏ); 2 lọt vì ca test chưa tách được điều kiện (số toạ độ lẻ, liên kết tới chính nó) — đã bổ sung, chạy lại đỏ.
- Chưa kiểm / lý do: CSDL dev `cmsnext` chưa cập nhật lược đồ (việc của chủ dự án); chưa nối vào Server (MAP-04) nên chưa chạy app thật; sao lưu / khôi phục CSDL có ảnh lớn chưa thử. Codex chưa review.
- Ghi cho phiếu sau:
  - MAP-04: nối `EfMapStore`, `EfMapImageStore`, `CatalogLoader`; `SiteInUseElsewhere` cộng thêm bản đồ (CSDL đã chặn bằng khoá ngoại, `--no-db` thì chưa); nơi lưu trong bộ nhớ phải làm giống CASCADE.
  - MAP-06: xoá kênh xong phải đọc lại danh mục bản đồ (bản nhớ còn giữ mục đã mất tới lúc đó).
  - Đề nghị phiếu nhỏ (như LCB-03): sửa kỳ vọng của `Migration_creates_identity_tables…`.

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
