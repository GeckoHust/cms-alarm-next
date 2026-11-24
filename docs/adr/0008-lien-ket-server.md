# ADR 0008 — Liên kết server: trung tâm kéo dữ liệu từ site từ xa

- Ngày: 2026-11-24
- Trạng thái: Đã chốt (chủ dự án) — chưa triển khai

## Bối cảnh

Nhiều server onsite chạy độc lập tại nhiều địa điểm; cần một server giám sát và thao tác qua chúng. Onsite không được phụ thuộc trung tâm.

## Quyết định

- Một loại server, một bộ cài. Trung tâm là server đầy đủ (có thiết bị riêng) bật thêm vai trò tuỳ chọn [7] Federation (`Roles:Federation`,
  mặc định tắt). Bổ sung ADR 0001; vai trò lõi vẫn luôn bật.
- Trung tâm mở HTTPS tới onsite và **kéo** thay đổi theo cursor `(epoch, seq, eventId)`. Onsite không đẩy, không giữ ACK; realtime chỉ là tín hiệu.
- Onsite sở hữu cấu hình, trạng thái, báo động và quyết định cuối. Trung tâm giữ bản sao trong bảng `fed_*`, không chạy lại rule.
- Site tại chỗ giữ bảng `sites`; server được thêm là site từ xa. Chỉ xuất dữ liệu tại chỗ.
- Kết nối bằng tài khoản người dùng onsite; quyền của tài khoản đó là giới hạn trên. Người thao tác trung tâm là thông tin khai báo, chưa xác thực.
- Không xếp hàng thao tác khi mất liên lạc; lệnh không rõ kết quả không chạy lại.
- ADR 0002 giữ nguyên: mỗi server nối thẳng thiết bị của mình, Device Gateway không có outbox. Server onsite không phải Edge; nhật ký thay đổi
  nằm ở tầng nghiệp vụ. Server không nối thiết bị của site từ xa.

## Hệ quả

- Trung tâm phải tới được onsite (VPN / IP). Sau NAT không VPN: chưa hỗ trợ.
- Cần nhật ký thay đổi cùng giao dịch, ServerId / epoch, revision cho kênh, quyền / phạm vi, `security_version` trước khi làm liên kết.
- Hai server có thể khác phiên bản: hợp đồng liên kết có version riêng, hỗ trợ N / N−1.
- Trung tâm bị chiếm có thể khai sai người thao tác, trong giới hạn quyền tài khoản kết nối.

## Phương án đã loại

- Outbox onsite đẩy + ACK: outbox đầy khi trung tâm tắt lâu, onsite phải biết trung tâm.
- Chế độ Central riêng: trung tâm cần chạy độc lập và có thiết bị riêng.
- Broker ngoài: thêm thành phần phải cài, trái ADR 0001.

## Tham chiếu

`docs/Ke-hoach-lien-ket-server.md`; ADR 0001, 0002, 0007.
