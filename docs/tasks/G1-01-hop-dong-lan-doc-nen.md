# G1-01 — Sửa hợp đồng: lần đọc nền, mất kết nối, lệnh khi chưa kết nối — 2026-11-20

Trạng thái: Chờ kiểm tra
Loại: Hợp đồng (sửa nội dung tệp dùng chung — chỉ luồng B làm; luồng A không sửa các tệp này tới khi gộp xong)
Người triển khai: Claude (luồng B, nhánh `lane/b`)
Người kiểm tra: Codex

## Đọc trước
`CLAUDE.md`, `docs/Lo-trinh-trien-khai.md` mục 3, `docs/adr/0007-hop-dong-device-gateway.md`,
`docs/Kich-ban-nghiep-vu-ban-cu.md` KB-07–KB-10 và mục 5.1.

## Bối cảnh
G1-D phát hiện hợp đồng G1-00 lệch hành vi bản cũ: ADR 0007 và chú thích `PointChange.OldValue` ghi "lần đọc nền sau mỗi lần kết nối /
kết nối lại". Bản cũ chỉ đọc nền **một lần mỗi lần chạy**; thay đổi xảy ra trong lúc mất kết nối phải **báo động như thay đổi thường** (KB-08).
Làm theo hợp đồng hiện tại thì đột nhập trong lúc mất kết nối bị nuốt (P1). Phải sửa trước G1-B2 vì `ChangeDetector` cài đặt đúng quy ước này.

Đồng thời làm rõ ba quy ước G1-B2 cần (không đổi kiểu dữ liệu, chỉ đổi mô tả):

## Quyết định (chủ dự án đồng ý 2026-11-20: Q-01a, Q-01b, Q-01d, Q-01e; Q-01c là hệ quả của quy tắc "Không rõ ≠ thất bại", ghi trong báo cáo để chủ dự án xác nhận)
| Mã | Câu hỏi | Chốt |
|---|---|---|
| Q-01a | Khi nào phát lần đọc nền? | Lần kết nối thành công **đầu tiên** của kết nối trong một lần chạy Server, và lần đầu sau khi **định nghĩa kết nối đổi** ngoài chu kỳ đọc (Host/Port/driver/node/tham số driver, hoặc tắt → bật lại). Chỉ đổi `PollInterval` → không đọc nền. Kết nối lại vì lỗi mạng → **không** đọc nền, so với trạng thái đã biết. Đánh đổi: thay đổi xảy ra trong vài giây áp cấu hình mới có thể không báo — chấp nhận vì do quản trị chủ động thao tác |
| Q-01b | "Mất kết nối" được phát khi nào? | Kết nối hỏng và **không kết nối lại được trong 10 s** (cấu hình được theo kết nối) → `Disconnected`. Kết nối lại trong thời gian đó → không phát gì. `Connecting` chỉ phát một lần khi bắt đầu kết nối lần đầu, không phát mỗi lần thử lại |
| Q-01c | Lệnh gửi khi kết nối đang mất? | Trả `Failed` ngay (chắc chắn chưa gửi tới thiết bị). `Unknown` chỉ khi lệnh **có thể** đã tới thiết bị (hết giờ, đứt giữa chừng) |
| Q-01d | Lệnh `Unknown` mà kết nối mất trước khi đối soát? | Chờ ảnh chụp đầu tiên sau khi kết nối lại; quá **60 s** chưa đối soát được → `CommandCompleted` với `Unknown` (không đổi thành `Failed`) |
| Q-01e | Đầu vào DI có lọc nhiễu (debounce) không? | **Không** mặc định — xung ngắn của hàng rào / nút nhấn phải lọt qua; giữ mục tiêu độ trễ ≤ 2 s. Nếu sau này cần thì thêm tham số theo điểm (phiếu riêng) |

## Yêu cầu / tiêu chí nghiệm thu
1. ADR 0007 mục "Quy ước" ghi đúng Q-01a…Q-01e đã chốt; thêm dòng lịch sử "Sửa bởi G1-01" kèm lý do (KB-08).
2. `DeviceGatewayEvent.cs`: chú thích `PointChange.OldValue`, `IsBaseline`, `ConnectionState.Disconnected`, `CommandCompleted` khớp ADR.
   **Không** đổi tên / kiểu / thứ tự tham số — mã đã biên dịch của luồng A không bị ảnh hưởng.
3. `.\build.ps1 -SkipWeb -SkipMobile` xanh (test hiện có không đổi kết quả).

## Được sửa — CHỈ các tệp này
- `docs/adr/0007-hop-dong-device-gateway.md`
- `src/DeviceGateway/CmsAlarmNext.DeviceGateway.Abstractions/DeviceGatewayEvent.cs` — chỉ chú thích XML
- `docs/tasks/G1-01-hop-dong-lan-doc-nen.md` — chỉ ghi Kết quả và trạng thái.

## Không được
- Đổi chữ ký kiểu trong `Abstractions`; sửa `docs/Kich-ban-nghiep-vu-ban-cu.md` (tài liệu luồng A); cài đặt `ChangeDetector` (G1-B2).
- Commit ngoài nhánh `lane/b`, push, gộp nhánh.

## Bẫy liên quan
- Tệp dùng chung: sau khi commit, **điểm đồng bộ** — chủ dự án gộp `lane/b` vào `main`, luồng A cập nhật từ `main` trước G1-A3/G1-A4
  (Ingest phải hiểu: `PointChange` sau kết nối lại là chuyển trạng thái thật, có thể đến trễ so với lúc xảy ra).
- `OccurredAt` của thay đổi phát hiện sau kết nối lại là lúc Server **thấy**, không phải lúc xảy ra — ghi rõ trong ADR để báo cáo không hiểu nhầm.

## Tự kiểm
- `.\build.ps1 -SkipWeb -SkipMobile`; `git diff --stat` chỉ 3 tệp trên; `git diff` của `.cs` chỉ có dòng `///`.

## Kết quả — người triển khai ghi
- Tệp đã sửa: `docs/adr/0007-hop-dong-device-gateway.md` (mục Quy ước: lần đọc nền, kết nối lại, không lọc nhiễu đầu vào, lệnh khi mất kết nối,
  đối soát `Unknown` 60 s, `Connecting`/`Connected`/`Disconnected` 10 s; dòng Trạng thái ghi G1-01);
  `DeviceGatewayEvent.cs` (chỉ chú thích XML + một dòng trống trong enum).
- Đã kiểm / kết quả: `.uild.ps1 -SkipWeb -SkipMobile` xanh — 0 warning, test 37/37. `git diff` của `.cs` chỉ có dòng `///` và một dòng trống;
  không đổi chữ ký kiểu.
- Chưa kiểm / lý do: chỉ là hợp đồng — hành vi được cài đặt và test ở G1-B2.
- **Cần chủ dự án xác nhận:** Q-01c (lệnh khi mất kết nối → `Failed` ngay) và hai giá trị mặc định 10 s / 60 s — suy ra từ đề xuất đã đồng ý, chưa được hỏi riêng.
- **Điểm đồng bộ:** gộp `lane/b` vào `main` để luồng A dùng quy ước mới trước G1-A3 / G1-A4.
- Commit: `03fd904` trên `lane/b`.

## Kiểm tra — người kiểm tra ghi
- Đúng phạm vi và tiêu chí:
- Kết luận / phần cần sửa:
