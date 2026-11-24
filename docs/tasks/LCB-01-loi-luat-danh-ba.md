# LCB-01 — Lõi luật cảnh báo và danh bạ: model, luật, danh mục, "Cần xem lại" — 2026-11-24

Trạng thái: Chờ kiểm tra (chủ dự án duyệt kế hoạch bản 2 và giao 2026-11-24; Claude làm xong cùng ngày, chưa commit)
Loại: Lõi (Core)
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-luat-canh-bao.md` mục 1, 3.1, 3.2, 3.5, 3.6, 3.8.

## Bối cảnh
Phiếu nền của module Luật cảnh báo: luật nằm ở Core, dùng chung cho CSDL (LCB-03) và `--no-db`. Chưa có bộ quyết định (LCB-02), CSDL, giao diện.

## Yêu cầu / tiêu chí nghiệm thu
1. Luật đúng **một** đầu vào DI; một đầu vào có nhiều luật (như CMS cũ). Đủ trường ở kế hoạch 3.2, kiểm giá trị: ưu tiên 0–4, 1–100 giây, Từ ≠ Đến, ≤ 4 camera, preset 1–20 / tour 1–8 cần camera,
   output 30–86400 giây, người nhận có ≥ 1 kênh gửi.
2. Tên luật bắt buộc, duy nhất không phân biệt hoa / thường.
3. `RuleCatalogService`: thêm / sửa, tạo cho nhiều đầu vào, sao chép sang đầu vào **chưa có luật** (tên `AL_<tên kênh>` không trùng), sửa hàng loạt, xoá hẳn; nguyên khối; kiểm `rules.manage` (fail-closed);
   chưa nạp ⇒ từ chối; `revision` cũ ⇒ báo; lỗi lưu ⇒ bộ nhớ không đổi và lần ghi sau đọc lại trước.
4. Tham chiếu (kênh, camera, người nhận): không có ⇒ từ chối; đã xoá mềm ⇒ không thêm mới được nhưng luật đang có vẫn sửa được phần khác; danh mục chưa nạp (**chưa rõ**) ⇒ không coi là "không có".
5. "Cần xem lại" theo kế hoạch 3.5; tham chiếu chưa rõ ⇒ "chưa kiểm được", không phải cảnh báo.
6. Danh bạ: ≥ 1 địa chỉ (điện thoại / email / Zalo ID), kiểm định dạng; kiểm `notifications.manage`; xoá mềm, khôi phục, bật / tắt; đang dùng trong luật ⇒ không xoá được; **không biết** có đang dùng hay không ⇒ cũng không xoá.
7. Số điện thoại, email, Zalo ID không có trong nhật ký thao tác và `ToString`.

## Được sửa — CHỈ các tệp này
- `src/Server/CmsAlarmNext.Core/Common/**`, `EventAlarm/**`, `Notification/**` (mới)
- `tests/CmsAlarmNext.Core.Tests/{Contact*, Rule*, Catalog*}.cs` (mới)
- `docs/Ke-hoach-luat-canh-bao.md` — chỉ dòng trạng thái; `docs/tasks/LCB-01-loi-luat-danh-ba.md` — Kết quả và trạng thái.

## Không được
- Sửa ngoài danh sách (cần thì ghi vào phiếu, báo chủ dự án), kể cả 6 tệp CAM-05 đang chờ commit; thêm gói NuGet; chạy test PostgreSQL; commit khi chưa yêu cầu; push.

## Bẫy liên quan
- `Model/` không phụ thuộc `Ports/`, `UseCases/`; Core không gói ngoài.
- `record` so danh sách theo tham chiếu ⇒ "không đổi gì" vẫn thành có đổi; danh sách phải so theo nội dung và có thứ tự cố định.
- Không rõ ≠ không có (kênh, camera, người nhận, đang dùng).
- Tệp `.cs` / `.md` CRLF (Write tạo LF ⇒ đổi). Build `--artifacts-path` thư mục tạm (bản đang chạy khoá `bin`).

## Tự kiểm
- `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test CmsAlarmNext.sln`.
- Phá thử các điều kiện chính, test phải đỏ.

## Kết quả — người triển khai ghi
- Commit: chưa (chủ dự án chưa yêu cầu), nhánh `main`.
- Tệp đã sửa (đều mới, không đụng tệp có sẵn; 14 tệp lõi 1 579 dòng, 5 tệp test 1 056 dòng):
  - `Core/Common`: `ValueList` (danh sách so theo nội dung), `Lookup` (chưa rõ / không có / có, mặc định chưa rõ), `CatalogService` (khung ghi danh mục).
  - `Core/EventAlarm`: `Model/{AlarmRule, RuleProblems, RuleRules, RuleCatalogState, RuleWarnings}`, `Ports/RulePorts`, `UseCases/RuleCatalogService`.
  - `Core/Notification`: `Model/{Contact, ContactRules}`, `Ports/ContactPorts`, `UseCases/ContactCatalogService`.
  - Test: `CatalogFakes`, `CatalogCommonTests`, `ContactCatalogServiceTests`, `RuleRulesTests`, `RuleCatalogServiceTests`.
- Quyết định nhỏ khi làm:
  - Khung ghi (quyền → áp luật → lưu → công bố, đọc lại sau lỗi) đặt ở `CatalogService` dùng chung cho luật và danh bạ, cùng cách với `CameraCatalogService`; **không** sửa Camera.
  - Camera, output, người nhận của luật được bỏ trùng và xếp thứ tự cố định khi lưu (CSDL không giữ thứ tự); cùng một người nhận khai hai lần thì gộp kênh gửi.
  - Tạo cho nhiều đầu vào / sao chép khi danh mục thiết bị chưa nạp ⇒ từ chối (chưa biết tên kênh để đặt tên luật). Thêm / sửa một luật thì không bị chặn.
  - Sao chép và tạo hàng loạt từ chối đầu vào đã có luật; thêm từng luật vẫn cho một đầu vào nhiều luật (KB-27).
  - Danh bạ: mỗi người một số, một email, một Zalo ID (CMS cũ gõ nhiều giá trị cách nhau bằng `;`); tên người **không** bắt buộc duy nhất. Nhật ký chỉ ghi tên và trường nào đổi.
  - Tích SMS mà người nhận không có số: cho lưu, hiện "Cần xem lại" (không chặn).
- Đã kiểm / kết quả: build cả solution 0 cảnh báo; `dotnet test` 876/876 (Core 327, Infrastructure 160, Server.Ui 389; trước phiếu 786). Phá thử 63 chỗ trên bản chép ngoài repo: lần đầu
  59 đỏ, 4 sống sót vì thiếu ca test (email `A<a@b.vn>`, email có khoảng trắng trong ngoặc kép, khoảng trắng ở `NameKey`, không tích SMS mà thiếu số); thêm ca rồi chạy lại 4 chỗ đó — đều đỏ.
- Chưa kiểm / lý do: chưa có nơi lưu CSDL (LCB-03) nên chưa kiểm trùng tên, khoá ngoại, hai nơi cùng sửa trên PostgreSQL; adapter thiết bị / camera / danh bạ và `IContactUsage` nối ở LCB-03 / 05;
  bộ quyết định (lịch, rearm, ARM) ở LCB-02. Test PostgreSQL và Core video thật không chạy. Codex chưa review.
- Ghi nhận cho phiếu sau: xoá người nhận và lưu luật là hai danh mục, hai khoá riêng — lưu luật đúng lúc người nhận bị xoá thì luật còn trỏ người đã xoá; luật hiện "Cần xem lại" (kế hoạch 3.5), không chặn ở CSDL.

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
