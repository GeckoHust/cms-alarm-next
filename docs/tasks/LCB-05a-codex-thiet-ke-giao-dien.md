# LCB-05a — Thiết kế giao diện module Luật cảnh báo — 2026-11-24

Trạng thái: Cần sửa (Codex làm xong 2026-11-24, Claude kiểm cùng ngày: K1–K10 chờ chủ dự án duyệt cách xử lý)
Loại: Thiết kế (tài liệu + bản vẽ) — **không viết mã sản phẩm**
Người triển khai: Codex
Người kiểm tra: Claude (đối chiếu từng yêu cầu, từng bẫy), rồi chủ dự án duyệt

## Đọc trước
`AGENTS.md`, `CLAUDE.md`; `docs/Ke-hoach-luat-canh-bao.md` (đã duyệt: mục 1, 2, 3.2–3.5, 3.7, 3.8, 6); **bản nháp** `docs/tasks/LCB-05-trang-luat.md` (Claude viết, dùng làm đầu vào — được đề xuất khác);
`docs/reviews/2026-11-24-giao-dien-luat-canh-bao/scope.md` (tiêu chí, 13 điểm cần soi, phần đã chốt) và ảnh trong `anh/`; `docs/Ke-hoach-giao-dien-server.md` mục 2, 4, 5; `docs/Kich-ban-nghiep-vu-ban-cu.md` KB-27…32, 43, 48, L-06, L-08, L-12.
Mã để bám: `src/Server/CmsAlarmNext.Core/EventAlarm/Model/*.cs`, `src/Server/CmsAlarmNext.Server.Ui/{Theme/UiTheme.cs, Controls/*.cs, Pages/CamerasPage.cs, Pages/ContactsPanel.cs, Pages/ContactDialogs.cs, Pages/CameraEditorDialog.cs, Pages/VmsChannelControls.cs, Pages/DeviceDialogs.cs}`.
Form cũ (**chỉ đọc**): `D:\My Projects\Github\cms_alarm_x64\CMS\Device Properties\AlarmProperty*`, `CMS\frmCopyAlarmTo*`.

## Bối cảnh
Lõi luật, bộ quyết định, CSDL, danh bạ đã xong (LCB-01…04). Trang Luật chưa có mã. Cần thiết kế giao diện đủ chi tiết để Claude viết mã WinForms mà không phải đoán, và để chủ dự án xem duyệt.

## Yêu cầu / tiêu chí nghiệm thu
1. **`docs/thiet-ke/luat-canh-bao/thiet-ke.md`** (tiếng Việt, ≤ 700 dòng), đủ các màn hình:
   M1 trang Luật – tab Luật · M2 tab Đầu vào chưa có luật · M3 hộp luật – Chung · M4 – Hành động · M5 – Người nhận · M6 tạo cho nhiều đầu vào · M7 sao chép sang đầu vào khác · M8 sửa hàng loạt ·
   M9 xoá luật · M10 xoá kênh (tách "luật bị xoá" / "luật mất output") · M11 xoá camera · M12 Thử luật · M13 các hộp chọn (camera, output, người nhận).
   Mỗi màn hình có: bố cục; từng ô (nhãn, control, giới hạn, mặc định, khi nào mờ / ẩn); hành vi; phím tắt và thứ tự Tab; trạng thái **rỗng, chưa đọc được (luật / thiết bị / camera / danh bạ), đang bận, lỗi theo ô,
   thiếu quyền, phiên hết hạn lúc lưu, vừa sửa ở nơi khác, vừa bị xoá** (trạng thái nào không áp dụng thì ghi "không áp dụng").
2. **`docs/thiet-ke/luat-canh-bao/mockup.html`**: một tệp tự chứa (không mạng, không thư viện / phông ngoài), nền tối lấy màu từ `UiTheme.cs`, vẽ đủ M1–M13 và các trạng thái chính; có nút đổi **VI / EN** và nút xem **100 % / 150 %**;
   khung trang 1280 × 760 không tràn ngang; có dữ liệu mẫu tên dài 200 ký tự, luật "Cần xem lại", "chưa kiểm được hết", một đầu vào nhiều luật.
3. **Bảng phủ đủ, không sót giá trị nào:** mọi trường của `AlarmRuleDraft`, `RuleActions`, `ActiveTime`, `RuleRecipient`; mọi giá trị của `RuleField`, `RuleIssue`, `RuleWarningKind`, `RuleBlock`, `SignalKind`, `ArmState`, `ArmCondition` → hiện ở
   màn hình nào, chữ VI và EN gì. Bảng ô của form CMS cũ → chỗ mới hoặc "bỏ" kèm lý do.
4. **Bảng "Khác bản nháp LCB-05":** mỗi chỗ đề xuất khác ghi mục nháp, thiết kế mới, lý do theo kịch bản thao tác. Không khác thì ghi "giữ".
5. Trả lời 13 điểm cần soi trong `scope.md`, mỗi điểm 1–3 câu, trỏ tới màn hình.
6. Câu hỏi cho chủ dự án: tối đa 5, mỗi câu kèm đề xuất.
7. Không có đường thao tác nào khiến người dùng tưởng luật đang bảo vệ mà thật ra không; "chưa biết" không hiện như "không có" hay "bình thường".

## Đã chốt — phải theo
- Mỗi luật **một** đầu vào DI, một đầu vào có nhiều luật (KB-27); giữ logic CMS cũ ở chỗ không chốt khác. Luật **xoá hẳn**. Tên duy nhất, gợi ý `AL_<tên kênh>`.
- ARM theo Site (thiết bị chưa có Site là nhóm riêng có trạng thái xác định); Khi ARM / Luôn báo. ARM không rõ ⇒ vẫn báo kèm nhãn.
- Mặc định luật mới: ưu tiên 0, đang bật, 5 giây, Cả ngày, Khi ARM, output 60 giây, **không tích hành động nào kể cả Nhấp nháy bản đồ** (chủ dự án chốt 2026-11-24).
- Người nhận từ Danh bạ; trang luật **không hiện** số điện thoại / email / Zalo ID, chỉ có / chưa có. Tích kênh mà thiếu địa chỉ: cho lưu, hiện "Cần xem lại". Thêm người mới cần `notifications.manage`.
- Xem tự do; ghi cần `rules.manage`, kiểm lại trước khi lưu. Danh mục luật chưa đọc được ⇒ không cho xoá kênh.
- Chữ "Luật cảnh báo" (EN "Alarm rules"). Đợt này không gửi tin, không bật output, không phát âm thanh, không hình: chỗ nào chưa chạy thật phải ghi rõ trên màn hình.
- Bỏ: thẻ, điều khiển đèn. Chọn tệp âm thanh để sau. Ô "Chọn thư mục ảnh": chờ chủ dự án, cho ý kiến.
- Chỉ dùng control sẵn có (`UiGrid`, `FormGrid`, `StatusChip`, `TabHeader`, `SectionLine`, `IntBox`, `DarkComboBox`, `UiMenus`, `SitePicker`, `DeviceDialogBase`, mẫu `AddVmsChannelsDialog`); cần control mới thì nêu lý do, không thêm gói.

## Được sửa — CHỈ các tệp này
- `docs/thiet-ke/luat-canh-bao/thiet-ke.md`, `docs/thiet-ke/luat-canh-bao/mockup.html` (mới)
- `docs/tasks/LCB-05a-codex-thiet-ke-giao-dien.md` — chỉ mục Kết quả và dòng Trạng thái.

## Không được
- Sửa bất kỳ tệp nào khác (mã nguồn, kế hoạch, LCB-05, scope, resx); thêm gói; tạo project; commit / push / đổi nhánh.
- Chạy app, test PostgreSQL, kết nối CSDL / thiết bị / VMS / mạng; dừng tiến trình đang chạy; đọc `.run/`, `%USERPROFILE%\.codex`, pgpass, tệp có mật khẩu hay khoá.
- Đưa thông tin cá nhân thật vào mockup (dùng số 0900 000 …, miền `example.com`).

## Bẫy liên quan
- L-06: Từ = Đến hoặc thiếu một đầu không được lưu; khung qua nửa đêm hợp lệ; Đến tính trọn giây.
- KB-31 / L-12: ô Nhấp nháy ở CMS cũ không có tác dụng (luôn làm) — bản mới có tác dụng thật.
- Luôn báo vẫn bị chặn bởi: luật tắt, ngoài khung giờ, đầu vào đang bỏ qua, lần đọc nền, nghỉ tối thiểu — chữ không được gợi ý "luôn luôn báo trong mọi trường hợp".
- Cần xem lại tách khỏi bật / tắt; luật tắt vẫn có thể cần xem lại; tham chiếu chưa nạp là "chưa kiểm được", không phải cảnh báo.
- Nút tắt trên nền tối gần như mất chữ: chỉ tắt khi đang bận, chọn sai thì báo ở dòng trạng thái. Enter không được xoá.
- EN thường dài hơn VI; thanh lệnh trang Luật có nhiều nút + ô tìm.
- Tệp `.md`, `.html` trong repo: UTF-8, xuống dòng CRLF.

## Tự kiểm (ghi kết quả vào mục Kết quả)
- Với từng enum ở yêu cầu 3: liệt kê mọi giá trị và xác nhận có trong `thiet-ke.md`.
- `mockup.html`: không có `http://`, `https://`, `<script src`, `<link`, `@import`; kiểm cú pháp; nêu cách đã xem (nếu không xem được trên trình duyệt thì ghi "chưa xem").
- `git status --short`: chỉ ba tệp được phép (ngoài các tệp chưa commit có sẵn: LCB-05 và thư mục review).

## Kết quả — người triển khai ghi
- Người thực hiện: Codex, 2026-11-24. Bản thiết kế chờ Claude kiểm và chủ dự án duyệt; chưa coi là nghiệm thu giao diện WinForms.
- Tệp đã sửa: tạo `docs/thiet-ke/luat-canh-bao/thiet-ke.md` và `docs/thiet-ke/luat-canh-bao/mockup.html`; phiếu này chỉ đổi dòng Trạng thái và mục Kết quả.
- Đã đọc hướng dẫn, tài liệu Đọc trước, mã model/UI liên quan, form CMS cũ (chỉ đọc) và xem đủ ảnh mốc 1–7. Không sửa sản phẩm, không dùng mạng, không chạy app, không đọc .run hoặc tệp bí mật, không commit/push.
- Thiết kế: M1–M13, bảng từng ô/giới hạn/mặc định/VI–EN, phím/Tab, ma trận trạng thái, đối chiếu control CMS cũ, bảng Khác bản nháp LCB-05, trả lời 13 điểm cần soi và đúng 5 câu hỏi Q1–Q5. Tài liệu 386 dòng tại lúc tự kiểm, dưới giới hạn 700.
- Đã kiểm enum bằng Node: mở 5 tệp nguồn chứa 7 enum, phân tích thân enum rồi tìm từng chuỗi Enum.Value trong thiet-ke.md. RuleField 16/16; RuleIssue 23/23; RuleWarningKind 15/15; RuleBlock 7/7; SignalKind 4/4; ArmState 3/3; ArmCondition 2/2 — tổng 70/70, không thiếu. Mọi giá trị liệt kê riêng, có màn hình và chữ VI/EN ở §6.
- Đã kiểm tham số record từ AlarmRule.cs: AlarmRuleDraft 9/9, RuleActions 9/9, ActiveTime 2/2, RuleRecipient 4/4 — tổng 24/24 có trong đặc tả; đã đối chiếu giới hạn với hằng nguồn.
- Mockup: kiểm cú pháp JavaScript bằng Node vm.Script; chạy hàm render trên DOM giả cho 15 cảnh (M13 tách a/b/c) × 13 trạng thái × 2 ngôn ngữ × 2 cỡ = 780 tổ hợp; kiểm thẻ HTML sinh ra đóng/mở đúng. Đã sửa ký hiệu AL_<tên kênh> thành chữ escape HTML sau khi phép kiểm phát hiện. Không phải kiểm bằng browser/WinForms.
- Kiểm tĩnh đạt: không có http://, https://, <script src, <link, @import trong mockup; 13 màu khớp UiTheme; tên mẫu đúng 200 ký tự; một DI hai luật, luật tắt vẫn Cần xem lại, luật vừa cảnh báo vừa chưa kiểm hết. Hai đầu ra UTF-8 không BOM, CRLF; giữ BOM gốc của phiếu nếu có.
- Đã kiểm phạm vi: git status --short ngoài LCB-05 và thư mục review có sẵn chỉ có hai đầu ra và phiếu LCB-05a (phiếu vốn chưa tracked). Kiểm bằng so nội dung phiếu trước/sau: ngoài dòng Trạng thái và mục Kết quả không đổi. Git cảnh báo không đọc được tệp ignore cá nhân; không đọc hoặc sửa tệp đó.
- Chưa kiểm: **chưa xem mockup trên trình duyệt**; chưa xác nhận trực quan không tràn ngang/cắt chữ ở 1280 × 760, VI/EN, 100%/150%, bàn phím/focus thực hoặc DPI WinForms. Môi trường không có sẵn Playwright/jsdom/parse5; không cài gói hoặc dùng mạng. CSS đã thiết kế reflow và cuộn thân, nhưng kiểm Node không chứng minh bố cục.
- Không chạy build/test sản phẩm vì chỉ thiết kế, không đổi mã sản phẩm; không chạy app, PostgreSQL, VMS, thiết bị, gửi tin, output, âm thanh/hình. Chưa đo 2 000 luật/20 000 DI hoặc mục tiêu <200 ms. Q2 là yêu cầu hợp đồng trước triển khai, không khẳng định backend hiện tại đã bảo đảm mọi race/Unknown commit.
- Cần Claude/chủ dự án: kiểm thiết kế và mở mockup cục bộ để duyệt; trả lời Q1–Q5 (thư mục ảnh, hợp đồng lưu đồng thời/đối soát, preset+tour, ảnh hưởng xoá camera chưa biết, giờ DST).

## Kiểm tra — người kiểm tra ghi
- **Người kiểm:** Claude, 2026-11-24 (Codex `codex-cli 0.167`, `gpt-6-astra`, mức `low`, sandbox chỉ ghi trong repo, tắt mạng; phiên `01a20e3c-6f4b-7021-be22-482839577741`).
- **Đúng phạm vi:** HEAD không đổi, chỉ thêm hai tệp được phép và mục Kết quả / Trạng thái; LCB-05 và thư mục review không đổi; 20 lệnh Codex chạy không đụng `.run`, pgpass, mạng, git ghi, `dotnet`. CRLF, không tài nguyên ngoài, không số / email thật.
- **Tiêu chí:** phủ 70/70 giá trị enum, 24/24 trường, không bịa giá trị; đủ M1–M13; ô form cũ đủ trừ `frmCopyAlarmTo.btnCancel`; màu đúng `UiTheme` (hai màu lạ chỉ ở thanh duyệt ngoài khung); `node --check` đạt.
  Xem bằng Edge ẩn: 780 cảnh không tràn khung, không cắt chữ; xem mắt M1, M3, M4, M5, M10, M12.
- **Kết luận: Cần sửa.** Không mục nào trái phần "Đã chốt". Mức tính theo hậu quả nếu viết mã như mô tả:

| Mã | Mức | Vị trí | Vấn đề → hậu quả | Đề xuất |
|---|---|---|---|---|
| K1 | P2 thường | M1 | Dải cảnh báo + hai hàng lọc + khung chi tiết mở sẵn chiếm chỗ: vùng lưới 233 px ở 100 % (≈ 7 dòng, trang Camera ≈ 16), 110 px ở 150 % (≈ 1,5 dòng) ⇒ cuộn mãi với vài chục luật | Khung chi tiết **gập sẵn**; ô tìm về hàng lệnh như ba trang đã có; dải cảnh báo một dòng mảnh, chỉ ở M1 |
| K2 | P2 thường | M3, M12 | M3 nội dung 799 px trong thân 481 px ở 100 %: khung giờ, nghỉ tối thiểu, ghi chú bị khuất — đúng chỗ dễ sai nhất (L-06). M12 kết quả bị khuất | Dùng `FormGrid` hai cột (Tên + Ưu tiên + Đang bật một hàng; Thiết bị + Kênh một hàng), bỏ dải trong hộp; M12 đặt ô nhập hai cột |
| K3 | P2 thường | M1 lưới | Cột Trạng thái ghi "Đang bật · ▲ Cần xem lại · ? chưa kiểm được hết" xuống hai dòng, trong khi lưới ảo cao cố định 28 px ⇒ trên WinForms bị cắt, mất đúng phần cảnh báo; và không nêu lý do ngay trong danh sách | Chữ ngắn một dòng: "● Bật ▲ Camera đã xoá (+1)", "? chưa kiểm hết" thành dấu riêng; lý do đủ ở tooltip / chi tiết |
| K4 | P2 thỉnh thoảng | M9, §5 | Chặn xoá luật khi chưa đọc được thiết bị — không cần: đầu vào sắp hết luật tính được chỉ từ danh mục luật | Không chặn; chưa biết tên kênh thì ghi "DIn" |
| K5 | P2 thỉnh thoảng | M12 (M3) | Một ô `DarkComboBox` cho mọi DI: 20 000 mục, không tìm nổi | Hai ô Thiết bị + Kênh như M3; ô thiết bị lọc theo chữ gõ |
| K6 | P2 thỉnh thoảng | G6 | **Đúng, phát hiện tốt:** `IntBox` rời ô là kẹp âm thầm (gõ 500 ⇒ 100) hoặc giữ giá trị cũ khi để trống | Giữ yêu cầu báo; khi viết mã xử lý ở hộp luật, không đổi `IntBox` dùng chung |
| K7 | P3 | M1 | Số trên chip và "x/y" đếm theo bộ lọc, ba trang đã có đếm cả danh mục; không ghi trong bảng "Khác bản nháp" | Theo ba trang đã có |
| K8 | P3 | §1 150 % | Thu menu trái còn 64 px, nhớ cột riêng từng cỡ: đụng `MainForm`, ngoài module | Bỏ; chỉ yêu cầu không tràn ở 150 % |
| K9 | P3 | M3–M8, M13 | Dải cảnh báo lặp ở mọi hộp (M5 hai dải) ⇒ người dùng bỏ qua | Chỉ ở M1; trong hộp ghi tại nhóm liên quan (output, người nhận, camera) |
| K10 | P3 | M1, M3, §7 | Tab Luật không đánh dấu đang chọn; M3 vẽ ưu tiên 0 còn M1 ghi 3 cho cùng luật; thiếu `btnCancel`; M12 mặc định ARM "Không rõ" | Sửa; M12 mặc định ARM |

- **Ý kiến về câu hỏi của Codex:** Q1 chờ chủ dự án (Claude đồng ý bỏ ô, Server quyết nơi lưu). **Q2 — đề nghị không sửa, hiếm:** giao diện Server là một tiến trình, nơi lưu đã so `revision`; sau lỗi chưa rõ, lần ghi sau đọc lại trước
  (`_needsReload`) nên tạo lặp bị chặn bởi trùng tên / `InputHasRule`. Q3 để G1-A5. **Q4 — đề nghị không chặn** xoá mềm camera, hiện "?" như xoá mềm thiết bị (LCB-03), vì khôi phục được. **Q5 — không cần:** nơi triển khai không có giờ mùa hè.
- **Nhận được từ bản của Codex, tốt hơn nháp:** bỏ chữ "24 giờ" khỏi "Luôn báo" và ghi rõ các điều kiện vẫn chặn; chữ Có / Chưa có thay dấu `[–]`; không đưa ghi chú danh bạ vào trang luật (có thể chứa số); tách chip "Chưa kiểm hết";
  hiện số mục chọn ngoài bộ lọc; mốc chạy theo từng luật ở Thử luật; liệt kê tên luật ở hộp Xoá kênh.
