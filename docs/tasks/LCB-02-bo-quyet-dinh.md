# LCB-02 — Bộ quyết định luật cảnh báo (`RuleEngine`), khung giờ, nhóm ARM — 2026-11-24

Trạng thái: Chờ kiểm tra (chủ dự án giao 2026-11-24; Claude làm xong cùng ngày, chưa commit)
Loại: Lõi (Core)
Người triển khai: Claude
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Ke-hoach-luat-canh-bao.md` mục 2, 3.3, 3.4, 5; `docs/Kich-ban-nghiep-vu-ban-cu.md` (KB-01, 02, 03, 06, 07, 08, 27–30, 43, 48; L-02, 06, 08); `docs/adr/0007-hop-dong-device-gateway.md`.

## Bối cảnh
Bộ quyết định là hàm thuần: nhận một thay đổi đầu vào, trả luật nào chạy / không chạy kèm lý do. Đợt này chỉ hộp Thử luật (LCB-06) dùng; G1-I1 / A4 / A5 nối tín hiệu thật vào sau, không viết lại.
Không đọc thiết bị, không ghi sự kiện, không gửi, không điều khiển.

## Yêu cầu / tiêu chí nghiệm thu
1. Đủ 10 quy tắc ở kế hoạch 3.3; không quy tắc nào khác CMS cũ ngoài các dòng ghi "Mới" / "Sửa".
2. Thuần: không đọc đồng hồ, không giữ trạng thái; hỏi hai lần ra cùng kết quả (hết L-02, L-08). Mốc chạy do nơi gọi giữ.
3. Mỗi luật của đầu vào có kết luận **Chạy / Không chạy** kèm **mọi** lý do; thứ tự cố định: ưu tiên lớn trước, rồi tên, rồi id.
4. Thời gian tối thiểu: **đúng** N giây vẫn bỏ qua, quá N giây mới chạy; lần bị bỏ qua không kéo dài mốc; đồng hồ lùi ⇒ không bỏ qua.
5. Khung giờ theo giờ địa phương của múi giờ truyền vào (tín hiệu mang giờ UTC), so tới giây, gồm cả hai đầu, qua nửa đêm được; khung hỏng (lọt từ ngoài) ⇒ coi như cả ngày, không im lặng (L-06).
6. ARM Không rõ ⇒ luật Khi ARM vẫn chạy kèm nhãn; thiết bị chưa có Site là nhóm ARM riêng có trạng thái xác định, không phải Không rõ; chưa tra được thiết bị ⇒ Không rõ.
7. Về bình thường ⇒ không luật nào chạy; báo "hết tín hiệu" cho output của luật có tích giữ, **không** lọc theo bật / tắt, khung giờ, ARM, bỏ qua (nhả output qua bộ chọn luật là lỗi L-02).

## Được sửa — CHỈ các tệp này
- `src/Server/CmsAlarmNext.Core/EventAlarm/Model/{RuleEngine, RuleDecision, ArmStates}.cs` (mới)
- `src/Server/CmsAlarmNext.Core/EventAlarm/Model/AlarmRule.cs` — chỉ `ActiveTime.Contains`
- `tests/CmsAlarmNext.Core.Tests/RuleEngineTests.cs` (mới)
- `docs/Ke-hoach-luat-canh-bao.md` — chỉ dòng trạng thái; `docs/tasks/LCB-02-bo-quyet-dinh.md` — Kết quả và trạng thái.

## Không được
- Sửa ngoài danh sách (cần thì ghi vào phiếu, báo chủ dự án), kể cả 6 tệp CAM-05 đang chờ commit; thêm gói NuGet; chạy test PostgreSQL; commit khi chưa yêu cầu; push.

## Bẫy liên quan
- `Model/` không phụ thuộc `Ports/`, `UseCases/`.
- So `>` hay `>=` ở thời gian tối thiểu và biên khung giờ: theo CMS cũ (`MainForm:1222-1251`).
- `From == To` mà so bằng `<=` thì luật chỉ còn hiệu lực một giây mỗi ngày — chính là L-06.
- Không rõ ≠ DISARM; `null` (chưa có Site) ≠ Không rõ.
- Tệp `.cs` / `.md` CRLF (Write tạo LF ⇒ đổi). Build `--artifacts-path` thư mục tạm (bản đang chạy khoá `bin`).

## Tự kiểm
- `dotnet build CmsAlarmNext.sln` 0 cảnh báo; `dotnet test CmsAlarmNext.sln`.
- Test ghi mã KB ở tên. Phá thử từng quy tắc và từng biên, test phải đỏ.

## Kết quả — người triển khai ghi
- Commit: chưa (chủ dự án chưa yêu cầu), nhánh `main`.
- Tệp đã sửa:
  - Mới: `EventAlarm/Model/RuleEngine.cs` (96 dòng), `RuleDecision.cs` (63), `ArmStates.cs` (29); test `RuleEngineTests.cs` (356).
  - Sửa: `EventAlarm/Model/AlarmRule.cs` — thêm `ActiveTime.Contains`, tách `ToSecond`. Không đụng tệp nào khác ngoài dòng trạng thái kế hoạch.
- Quyết định nhỏ khi làm:
  - Trả **mọi** lý do không chạy, không chỉ lý do đầu (Thử luật khỏi phải sửa từng cái rồi thử lại).
  - Giờ kết thúc khung tính **trọn giây**. CMS cũ so tới phần lẻ nên khung mặc định 00:00:00–23:59:59 im lặng trong giây cuối mỗi ngày.
  - Khung hỏng (lọt từ ngoài, giao diện và CSDL không cho lưu) coi như cả ngày.
  - "Hết tín hiệu" báo cả khi lần **đọc nền** thấy đầu vào bình thường (kế hoạch không nói): Server khởi động lại hoặc đổi Host khi đang giữ output thì không kẹt. Chỉ là thông báo, không tự nhả.
  - Đang bỏ qua mà đầu vào về bình thường: CMS cũ không xử lý gì; bản mới vẫn báo "hết tín hiệu" (cùng lý do).
  - Rearm và khung giờ tính theo thời điểm của tín hiệu, không theo lúc xử lý (hàng đợi chậm không làm sai).
- Đã kiểm / kết quả: build cả solution 0 cảnh báo; `dotnet test` 921/921 (Core 372, Infrastructure 160, Server.Ui 389; trước phiếu 876). Đủ KB-01, 02, 03, 06, 07, 08, 27–30, 43, 48. Phá thử 58 chỗ
  trên bản chép ngoài repo: lần đầu 57 đỏ, 1 sống sót (bỏ xếp theo id — id trong test có thứ tự băm trùng thứ tự id); sửa ca test, chạy lại chỗ đó — đỏ.
- Chưa kiểm / lý do: chưa có gì gọi bộ quyết định (Thử luật ở LCB-06, tín hiệu thật ở G1-I1 / A4); chưa có thiết bị thật, ARM thật, output thật. Test PostgreSQL không chạy (phiếu không đụng CSDL). Codex chưa review.
- Ghi nhận cho phiếu sau:
  - G1-I1 / A4: danh mục luật và ARM phải nạp xong mới xử lý tín hiệu (danh mục trống = "chưa có luật", không phải "chưa nạp"); quy đổi NO / NC nằm ở đây; ghi `NewRuns` ngay sau khi quyết định, bỏ mốc của
    luật đã xoá.
  - G1-A4: ARM mà không luật nào chạy thì sự kiện gọi là gì — CMS cũ vẫn ghi "Báo động" (KB-01), KB-02 bản mới chỉ nói lúc DISARM. Bộ quyết định chỉ trả `Abnormal` + danh sách luật chạy, **chưa** chốt tên. Hỏi chủ dự án khi làm A4.
  - G1-A5: người nhận tắt, camera xoá, output mất không được bộ quyết định lọc — nơi thực hiện phải xử lý ("Cần xem lại" chỉ để hiện).

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
