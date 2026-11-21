# G1-D — Kịch bản nghiệp vụ của bản cũ (CMS Alarm WinForms) — 2026-11-20

Trạng thái: Chờ kiểm tra
Loại: Phân tích (chỉ đọc repo cũ, không sửa code)
Người triển khai: Claude (luồng A, nhánh `lane/a`)
Người kiểm tra: Chủ dự án (xác nhận các mục [Cần hỏi]) + Codex

## Đọc trước
`CLAUDE.md`, `docs/Lo-trinh-trien-khai.md` (G1-D, G1-A3), `docs/lich-su/Tu-van-CMS-Next-kien-truc.md` mục 1.3, 2.

## Bối cảnh
Rule engine của bản mới (G1-A3) phải giữ đúng hành vi nghiệp vụ khách đang quen ở bản cũ, trừ chỗ cố ý thay đổi. Cần ghi lại hành vi
bản cũ thành kịch bản kiểm thử được, lấy từ **code thật** của `D:\My Projects\Github\cms_alarm_x64` (chỉ đọc).

## Yêu cầu / tiêu chí nghiệm thu
1. Tài liệu `docs/Kich-ban-nghiep-vu-ban-cu.md`, mỗi kịch bản dạng **Cho trước / Khi / Thì**, có mã (`KB-xx`) và trích dẫn `tệp:dòng` trong repo cũ.
2. Phủ tối thiểu: xử lý thay đổi đầu vào/đầu ra, lần đọc nền khi khởi động, ARM/DISARM (tay, theo lịch, bằng thẻ, bằng SMS, qua REST),
   bypass / tạm dừng đầu vào, chọn luật báo động (lịch, rearm, ưu tiên), hành động khi báo động (âm thanh, bản đồ, camera, output, thông báo),
   tự tắt còi / giữ output, giữ báo động hàng rào, trạng thái kết nối thiết bị, ghi sự kiện, xử lý sự kiện (cách xử lý / tình trạng),
   khác biệt Server / Client, biến thể OEM ICT.
3. Mỗi kịch bản có cột **Bản mới**: giữ nguyên / thay đổi có chủ đích (ghi lý do) / bỏ. Chỗ code không rõ → **[Cần hỏi]**, không đoán.
4. Danh sách lỗi / điểm yếu của bản cũ phát hiện khi đọc (không mang sang bản mới).

## Được sửa — CHỈ các tệp này
- `docs/Kich-ban-nghiep-vu-ban-cu.md` (mới)
- `docs/tasks/G1-D-kich-ban-nghiep-vu-ban-cu.md` — chỉ ghi Kết quả và trạng thái.

## Không được
- Sửa bất kỳ tệp nào trong `cms_alarm_x64`. Chạy CMS cũ. Kết nối thiết bị / CSDL.
- Commit ngoài nhánh `lane/a`, push.

## Bẫy liên quan
- Bỏ qua `.claude/worktrees/` của repo cũ (code cũ, dễ đọc nhầm).
- Phân biệt hành vi trên máy Server và máy Client (`StaticPool.isServer` / `isClient`).
- Hành vi trong code có thể khác tài liệu / thói quen — ghi theo code, đánh dấu chỗ nghi lỗi.

## Tự kiểm
- Mỗi kịch bản có trích dẫn `tệp:dòng` đọc lại được; mã `KB-xx` không trùng.
- `git diff --stat` chỉ có 2 tệp được phép.

## Kết quả — người triển khai ghi
- Tệp đã sửa: `docs/Kich-ban-nghiep-vu-ban-cu.md` (mới) — 61 kịch bản `KB-01`–`KB-61` (10 nhóm), 13 lỗi / điểm yếu `L-01`–`L-13`,
  7 câu hỏi `Q-D1`–`Q-D7`, mục 5 ảnh hưởng tới G1-00 / G1-A3 / G1-A5 / Migrator.
- Đã kiểm / kết quả: đọc code thật repo cũ (cây làm việc HEAD `1684079` + 30 tệp đang sửa); số dòng trích dẫn đã đối chiếu lại bằng grep;
  mã KB / L / Q không trùng; tài liệu không chứa giá trị bí mật; repo cũ không bị sửa (vẫn 30 tệp đang sửa như trước khi làm).
- **Phát hiện quan trọng:** hợp đồng G1-00 (ADR 0007) ghi "lần đọc nền sau mỗi lần kết nối lại" — trái hành vi bản cũ (KB-08: chỉ một lần
  mỗi lần chạy, thay đổi trong lúc mất kết nối vẫn phải báo động). Cần phiếu "Hợp đồng" sửa trước khi luồng B làm G1-B2.
  Repo cũ có access token Zalo viết cứng (L-13) — cần chủ dự án xử lý ở repo cũ.
- Chưa kiểm / lý do: không chạy bản cũ, không có thiết bị → các mục "nghi lỗi" (L-02, L-07, L-10) chưa xác nhận trên máy thật.
- Commit: `3c94ef2` trên `lane/a`.

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
