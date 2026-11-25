# MAP-01 — Lõi bản đồ: model, luật, cây, trạng thái, báo động, danh mục — 2026-11-25

Trạng thái: Chờ kiểm tra (chủ dự án duyệt kế hoạch và giao 2026-11-25; Claude làm xong cùng ngày)
Loại: Lõi (Core)
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-ban-do.md` mục 1, 2, 3.1, 3.3, 3.4, 3.5, 6.

## Bối cảnh
Phiếu nền của module Bản đồ: luật nằm ở Core, dùng chung cho CSDL (MAP-02) và `--no-db`. Chưa có CSDL, bộ vẽ, giao diện. Bản đồ thuộc vai trò [1] Directory (B1).

## Yêu cầu / tiêu chí nghiệm thu
1. Bản đồ mặt bằng: tên, site (null = chung), bản đồ cha, thứ tự, ghi chú, ảnh nền, các mục. Mục: đầu vào / đầu ra / camera / liên kết bản đồ, **tâm** 0..1, icon, cỡ icon 12–96, nhãn (ẩn, cỡ chữ 5–24, lệch),
   hàng rào (chỉ đầu vào; 2–200 điểm, dày 2–12). Một đối tượng tối đa một mục trên một bản đồ.
2. Tên bắt buộc, duy nhất trong cùng site + cha (không phân biệt hoa / thường). Không có vòng cha / con. Còn bản đồ con thì không xoá được; xoá bản đồ gỡ mọi liên kết trỏ tới nó.
3. Ảnh nền PNG / JPG / BMP ≤ 20 MB, ≤ 40 megapixel, kiểm từ **đầu tệp** chứ không theo đuôi tệp; dữ liệu ảnh không nằm trong trạng thái danh mục. Icon tự thêm: PNG ≤ 128 px.
4. `MapCatalogService`: lưu cả bản đồ một lần theo `revision`, xoá, đổi thứ tự, thêm / xoá icon; kiểm `map.edit` (fail-closed); chưa nạp ⇒ từ chối; lỗi lưu ⇒ bộ nhớ không đổi, lần ghi sau đọc lại trước.
5. Tham chiếu: không có ⇒ từ chối; đã xoá mềm ⇒ không thêm mới được nhưng mục đang có vẫn lưu được; danh mục chưa nạp (**chưa rõ**) ⇒ không coi là "không có".
6. Trạng thái theo bảng kế hoạch 3.4; Chưa rõ, Mất kết nối, Đã tắt, Bình thường là bốn thứ khác nhau; không dùng giá trị cũ khi mất kết nối / chưa rõ. NO / NC một hàm dùng chung.
7. Báo động: KB-50 (giữ N giây, báo lại thì tính lại), KB-51 + B2 (DISARM site xoá của luật Khi ARM, giữ của luật Luôn báo), KB-52 (báo động thắng mất kết nối). Đổi giờ máy không làm kẹt hay mất báo động.
   Nhảy tới bản đồ sâu nhất có đầu vào; ưu tiên thấp hơn cái đang xem thì không nhảy.
8. "Cần xem lại": mục trỏ đối tượng không còn / đã xoá, hàng rào không có luật nào tích nhấp nháy, bản đồ không có ảnh; chưa kiểm được ⇒ "chưa kiểm hết", không phải cảnh báo.

## Được sửa — CHỈ các tệp này
- `src/Server/CmsAlarmNext.Core/Maps/**` (mới), `src/Server/CmsAlarmNext.Core/Common/InputLevel.cs` (mới)
- `tests/CmsAlarmNext.Core.Tests/Map*.cs`, `ImageHeaderTests.cs` (mới)
- `docs/Ke-hoach-ban-do.md` — trạng thái và chỗ làm rõ khi làm; `docs/tasks/MAP-01-loi-ban-do.md` — Kết quả và trạng thái.

## Không được
- Sửa ngoài danh sách, kể cả các tệp LCB-05 đang chờ commit; thêm gói NuGet; chạy test PostgreSQL; commit khi chưa yêu cầu; push.

## Bẫy liên quan
- `Model/` không phụ thuộc `Ports/`, `UseCases/`; các vai trò trong Core không tham chiếu `Model` của nhau (trừ quyền ở `Directory.Model`) ⇒ bản đồ không dùng kiểu của EventAlarm / Media.
- `record` so danh sách theo tham chiếu ⇒ dùng `ValueList`, có thứ tự cố định (CSDL không giữ thứ tự).
- Không rõ ≠ không có. Dữ liệu cây hỏng (vòng, cha không còn) từ CSDL không được làm treo.
- Tệp `.cs` / `.md` CRLF (Write tạo LF ⇒ đổi). Build `--artifacts-path` thư mục tạm (bản đang chạy khoá `bin`).

## Tự kiểm
- `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test CmsAlarmNext.sln`.
- Phá thử các điều kiện chính, test phải đỏ.

## Kết quả — người triển khai ghi
- Commit: `01ea9b6`, nhánh `main`. Kiểm riêng bản commit (không có LCB-05): build 0 cảnh báo, test 1 154/1 154.
- Tệp đã sửa (đều mới, không đụng tệp có sẵn; 17 tệp lõi 1 811 dòng; 6 tệp test 1 458 dòng):
  - `Core/Common/InputLevel` (quy đổi NO / NC một chỗ).
  - `Core/Maps/Model`: `MapObject`, `MapItem`, `MapDraft`, `MapIcons`, `ImageHeader`, `MapProblems`, `MapRules`, `MapCatalogState`, `MapTree`, `MapStates`, `MapAlarms`, `MapWarnings`.
  - `Core/Maps/Ports/MapPorts`; `Core/Maps/UseCases`: `MapCatalogService`, `MapStateView`, `MapAlarmBoard`.
  - Test: `MapFakes`, `MapRulesTests`, `ImageHeaderTests`, `MapStatesTests`, `MapAlarmTests`, `MapCatalogServiceTests`.
- Quyết định nhỏ khi làm (chỗ khác chữ kế hoạch đã ghi lại ở mục 3.4, 3.5):
  - Báo động đang giữ thắng cả "chưa đọc được danh mục" (bảng 3.4 xếp dòng 1 trước dòng 5): báo động không được nấp sau dấu "?". Đã tắt và đang bỏ qua vẫn thắng báo động, như CMS cũ.
  - Chỉ báo động mới hoặc vừa tăng ưu tiên mới nhảy; báo lại của đầu vào đang giữ chỉ kéo dài thời gian nháy (CMS cũ lần nào cũng nhảy — đầu vào nảy thì màn hình qua lại liên tục).
  - Thời gian giữ theo đồng hồ đơn điệu, giữ theo (đầu vào, luật) để DISARM bỏ luật Khi ARM mà còn luật Luôn báo của cùng đầu vào.
  - Một lần lưu là cả bản đồ. Ảnh nền không nằm trong trạng thái; dữ liệu ảnh chỉ đi qua `MapChangeSet.ImagesAdded`. Thay bằng đúng ảnh đang có (cùng SHA-256) thì không ghi gì.
  - Thứ tự chỉ đổi qua `ReorderAsync` (phải đủ các bản đồ anh em); bản đồ mới hoặc vừa đổi site / cha đứng cuối.
  - Xoá bản đồ / xoá icon sửa luôn các bản đồ liên quan và tăng `revision` của chúng (không chỉ trông vào CASCADE) ⇒ ai đang sửa bản đồ đó được báo "vừa đổi ở nơi khác".
  - Bản đồ con khác site với bản đồ cha: cho phép (cây xếp theo bản đồ gốc).
  - Liên kết tới bản đồ trống hiện "không có mục" chứ không phải "bình thường".
  - Trường `kind` (mặt bằng / ngoài trời) chỉ ở CSDL (MAP-02), chưa có trong model.
- Đã kiểm / kết quả: build cả solution 0 cảnh báo; `dotnet test` 1 217/1 217 (Core 517, Infrastructure 197, Server.Ui 503; phần bản đồ 142 ca), trên cây làm việc **có** thay đổi LCB-05 chưa commit. Phá thử 122 chỗ trên bản chép
  ngoài repo: 113 bị bắt ngay (một chỗ do vòng lặp vô tận), 9 sống sót. Xử lý 9 chỗ: 5 chỗ bổ sung test, chạy lại đều đỏ; 1 chỗ do tham số thừa, đã bỏ; 3 chỗ để lại — kiểm độ dài đoạn JPEG < 2 (bỏ đi kết quả vẫn vậy), phân biệt hoa /
  thường khi xếp tên chỉ khác hoa thường, và việc nhả dữ liệu ảnh sau khi lưu (chỉ ảnh hưởng bộ nhớ, không có test). Đo 200 bản đồ × 100 mục (bản Debug): dựng lại toàn bộ trạng thái 20 ms, cây 0,25 ms.
- Chưa kiểm / lý do: chưa có nơi lưu CSDL (MAP-02) nên chưa kiểm khoá ngoại, trùng tên, hai nơi cùng sửa trên PostgreSQL, ảnh 20 MB; chưa có bộ vẽ / giao diện; ảnh **giải mã được** hay không do giao diện thử (MAP-04);
  chiều NO / NC và báo động thật cần thiết bị, G1-I1 / A5. Codex chưa review.
- Ghi cho phiếu sau:
  - MAP-02: `map_images` mỗi ảnh thuộc đúng một bản đồ (unique `maps.image_id`); nơi lưu tự cấp khoá cho `map_items` (model nhận diện mục bằng đối tượng).
  - MAP-04: ảnh JPG chụp điện thoại có thể mang hướng xoay EXIF mà GDI+ không tự xoay — kiểm khi chọn ảnh.
  - MAP-05 / 06: `IMapRuleUsage` chỉ tính luật **đang bật**; chuyển `RuleDecision` thành `MapAlarmSignal` (chỉ luật chạy và có `FlashMap`) ở lớp nối, vì các vai trò trong Core không dùng `Model` của nhau.

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
