# Kế hoạch — Liên kết server (thêm site từ xa)

> Ngày: 2026-11-24 · Người lập: Claude · Trạng thái: **chủ dự án duyệt 2026-11-24 (hướng + tài liệu); chưa code**. Quyết định: `adr/0008-lien-ket-server.md`.
> Mọi phần dưới đây là **thiết kế**, chưa triển khai. Mỗi bước code là một phiếu duyệt riêng, sau khi Codex review tài liệu này.

## 1. Mục tiêu

Nhiều server onsite chạy độc lập; một server (gọi là trung tâm) thêm được các server đó làm site từ xa để giám sát và thao tác.
Mất kết nối với trung tâm, onsite vẫn đủ đăng nhập, trực ban, báo động, điều khiển, cấu hình và thông báo.

## 2. Chủ dự án đã chốt (2026-11-24)

| # | Quyết định | Hệ quả |
|---|---|---|
| 1 | Trung tâm **kéo** dữ liệu; tới được onsite qua VPN / IP | HTTPS gọi thẳng; chưa làm kênh ngược qua NAT |
| 2 | **Một loại server.** Trung tâm có thiết bị riêng, chạy độc lập, và thêm được site khác | Không có chế độ Central / Onsite. Liên kết = vai trò tuỳ chọn [7] Federation, mặc định tắt |
| 3 | Trung tâm không nối thẳng thiết bị **của site từ xa** | Mọi thao tác đi qua server onsite |
| 4 | Site hai loại: **tại chỗ** (bảng `sites`, nhiều site mỗi server) và **từ xa** (server được thêm; các site của nó nằm dưới) | Không đổi tên Site; D7 tuần tự theo site tại chỗ giữ nguyên |
| 5 | Kết nối bằng **tài khoản người dùng onsite thông thường** | Không có tài khoản liên kết riêng, không chữ ký người thao tác |
| 6 | Onsite thu hẹp quyền: **ẩn** dữ liệu cũ, giữ theo hạn lưu | Lọc theo phạm vi hiện tại khi đọc |
| 7 | Vụ do trung tâm nhận: onsite **tiếp quản ngay**, bắt buộc lý do | Quyền riêng + nhật ký |
| 8 | Thông báo: **cả hai nơi gửi**, danh sách người nhận riêng | Trùng nếu khai cùng người — chấp nhận |
| 9 | 20 onsite, khoảng 500 điểm mỗi nơi, bù đủ 30 ngày; trung tâm giữ 1 năm | Nhật ký thay đổi ≥ 30 ngày, có trần dung lượng |

Ngoài phạm vi: nhiều tầng trung tâm, HA / failover, video từ xa, kênh ngược qua NAT.

## 3. Thành phần và luồng

```
 TRUNG TÂM (một server đầy đủ)                       ONSITE (một server đầy đủ)
 [1]…[6] site tại chỗ ── thiết bị trung tâm          [1]…[6] ── thiết bị onsite
 [7] Federation: mỗi site từ xa một worker              │ giao dịch nghiệp vụ + nhật ký thay đổi
      │  kéo snapshot / thay đổi, gửi lệnh               ▼
      └──────────── HTTPS (VPN) ───────────► [6] Client Gateway  /federation/v1
      ▼                                       kiểm tài khoản, quyền, phạm vi từng yêu cầu
 bảng fed_* + cursor (cùng giao dịch)
```

- Phía được thêm: endpoint `/federation/v1` trong Client Gateway, dùng chung UseCase với WPF. Không cần biết trung tâm tồn tại; không bật vai trò [7].
- Phía thêm: vai trò [7], `Roles:Federation=false` mặc định.
- Bảng riêng `fed_*`, khoá `(server_id, remote_id)`. Không ghi vào `sites` / `devices` / `cameras`: các onsite dùng chung `192.168.1.10:502` không vướng `ux_devices_address`.
- Chỉ xuất dữ liệu **tại chỗ**, không xuất lại site từ xa (tránh vòng lặp khi hai server thêm nhau). ServerId trùng server đã thêm hoặc chính mình ⇒ từ chối.
- Không cho một ADAM bị hai server đọc: hộp Thêm thiết bị tại trung tâm chỉ **cảnh báo** khi địa chỉ trùng thiết bị của site từ xa (IP trùng giữa các mạng là hợp lệ).

### Quyền sở hữu dữ liệu

| Dữ liệu | Nơi quyết định | Ở trung tâm |
|---|---|---|
| Báo động, vòng đời vụ | Onsite | Bản sao + lịch sử 1 năm; không chạy lại rule |
| Trạng thái sống | Onsite | Bản cuối + thời điểm + cờ cũ / không rõ |
| Danh mục, cấu hình | Onsite | Bản sao không bí mật; mở form sửa thì đọc lại từ onsite |
| Tín hiệu thô, nhật ký chi tiết, media | Onsite | Không sao chép |
| Người dùng onsite, mật khẩu thiết bị / camera, link RTSP / VMS | Onsite | **Không bao giờ** (DTO liệt kê trường cho phép, không truyền entity) |
| Người dùng trung tâm, khai báo kết nối, ghi chú điều phối | Trung tâm | Chủ sở hữu; ghi chú tách khỏi vòng đời vụ |

## 4. Đồng bộ

1. Nhật ký thay đổi ghi **cùng giao dịch nghiệp vụ**, dưới advisory lock tới khi commit, để `seq` đúng thứ tự commit (identity đơn thuần có thể bỏ sót giao dịch commit muộn). Xoá hẳn (hiện có: kênh, site) ghi tombstone.
2. Cursor `(epoch, seq, eventId)`; trung tâm lưu cursor cùng giao dịch với dữ liệu — không cần ACK. Onsite kiểm cặp `(seq, eventId)`; lệch ⇒ dừng, đồng bộ lại.
3. Snapshot và mốc `seq` đọc trong một giao dịch `REPEATABLE READ`, rồi kéo từ mốc đó. Áp dụng idempotent theo `(server_id, remote_id, version)`, trong cùng epoch chỉ nhận version lớn hơn; epoch mới thì thay bằng snapshot mới. Không sắp thứ tự theo giờ.
4. Khôi phục backup ⇒ `epoch` mới. Quên đổi epoch vẫn bị phát hiện ở bước 2 khi nhánh lịch sử khác nhau.
5. Mở rộng / thu hẹp phạm vi ⇒ `scopeVersion` đổi ⇒ snapshot lại phần được xem; phần ngoài phạm vi ẩn, xoá khi hết hạn lưu.
6. Quá 30 ngày hoặc chạm trần dung lượng: onsite xoá nhật ký cũ nhất, **không chặn báo động**; trung tâm snapshot lại và báo khoảng lịch sử thiếu.
7. SignalR chỉ báo "có mới". Mỗi worker có timeout, backoff + jitter, lô giới hạn; báo động trước lịch sử. Site chậm không giữ khoá hay giao dịch của site khác.
8. Mất liên lạc: hiện dữ liệu cuối + thời điểm, trạng thái "không rõ"; không suy ra thiết bị offline. Tách "mất liên kết", "Device Gateway đứng", "thiết bị mất kết nối".
9. Lưu `occurredAt` (onsite) và `receivedAt` (trung tâm); lệch giờ quá ngưỡng ⇒ cảnh báo.
10. Trung tâm mất CSDL: snapshot lại có throttle; lịch sử quá hạn giữ ở onsite chỉ lấy lại được từ backup trung tâm.

## 5. Danh tính server

- `ServerId` (uuid) + `epoch` trong CSDL; khoá bản cài nằm ngoài CSDL, bọc DPAPI (dùng lại `MachinePasswordProtector`). Không dùng IP / tên làm định danh.
- Lệch hoặc thiếu khoá (CSDL chép sang máy khác) ⇒ chỉ tắt liên kết, hỏi "chuyển máy" hay "bản mới"; chức năng tại chỗ vẫn chạy.
- Clone nguyên máy ảo giữ cả khoá: không tự phát hiện chắc chắn. Giảm rủi ro vì trung tâm chỉ gọi địa chỉ đã khai báo; lệch nhánh lộ ở bước kiểm cursor.

## 6. Quyền

- **Onsite** kiểm tài khoản kết nối, quyền, phạm vi ở từng yêu cầu. **Trung tâm** kiểm quyền người thao tác trước khi gửi. Onsite không tự kiểm được vế của trung tâm: quyền tài khoản kết nối là giới hạn trên.
- Nhật ký onsite: tài khoản **đã xác thực** + `serverId` trung tâm và người thao tác, cả hai **do trung tâm khai báo, chưa xác thực** (không dùng để cấp quyền, hiện rõ nhãn đó).
- Đăng nhập một lần lấy token + refresh. Sai mật khẩu, bị khoá, phải đổi mật khẩu ⇒ **dừng, báo, không tự thử lại** (khoá 5 lần / 15 phút của `LockoutPolicy` sẽ khoá cả người đang dùng tài khoản đó). 403 không phải hết phiên.
- Khuyến nghị mỗi trung tâm một tài khoản riêng, không dùng chung với trực ban. Tài khoản Quản trị: cho phép nhưng cảnh báo — tự có quyền mới khi nâng cấp.
- `security_version`: khoá / đổi mật khẩu / đổi vai trò, quyền có hiệu lực ở yêu cầu kế tiếp, đóng luồng realtime; lệnh kiểm lại ngay trước khi gửi thiết bị. (Hiện `AdminUser` giữ quyền chụp lúc đăng nhập.)
- Thêm quyền: xem, nhận / đóng / tiếp quản báo động, điều khiển output; phạm vi theo site / khu vực. Phạm vi rỗng = không có gì.
- Mật khẩu kết nối lưu mã hoá DPAPI ở trung tâm, không hiện lại. HTTPS kiểm chứng chỉ; chứng chỉ tự ký thì ghim ở lần thêm site, đổi chứng chỉ phải xác nhận.

## 7. Thao tác từ trung tâm

- Chỉ nhận khi onsite đang liên lạc; **không xếp hàng**, không tự chạy lại khi có mạng.
- Lệnh: `commandId`, epoch, hạn (onsite xét; lệch giờ quá ngưỡng ⇒ từ chối). Onsite ghi bền "đã nhận" **trước** khi gửi thiết bị. Trùng id ⇒ trả kết quả cũ; trùng id khác nội dung ⇒ từ chối. Bảng chống trùng giữ lâu hơn hạn lệnh.
- Sập giữa chừng / mất phản hồi ⇒ Unknown; chỉ hỏi lại theo `commandId`, không chạy lại. Lệnh giữ mức đối soát bằng trạng thái; **lệnh xung không đối soát được bằng ảnh chụp** ⇒ giữ Unknown, người trực quyết định.
- Báo động, ARM / DISARM: `expectedVersion`; sai ⇒ `409` + trạng thái mới, không tự ghi đè. Onsite quyết định cuối.
- Tiếp quản vụ: ngay, có quyền, bắt buộc lý do. Không tự nhả vụ khi mất mạng.
- Cấu hình: `Rejected / Saved / Applying / Applied / ApplyFailed / Unknown`; so `desiredRevision` với `appliedRevision` theo kết nối; áp dụng lỗi không tự hoàn tác. Kênh phải có revision (hiện `ChannelUpdate` không có — sửa NO/NC đồng thời ghi đè im lặng).

## 8. Thông báo

- Onsite và trung tâm gửi theo danh sách riêng; không nơi nào chờ nơi kia.
- Sự kiện gửi bù cũ hơn ngưỡng (**đề xuất 10 phút, cấu hình được**) không phát từng tin, gộp một tin tổng hợp; snapshot lần đầu không phát thông báo lịch sử.
- Leo thang onsite chỉ dừng khi yêu cầu nhận vụ **đã tới và được onsite chấp nhận**.

## 9. Lệch phiên bản

Bắt tay `contractVersion` + danh sách khả năng; hỗ trợ N và N−1 hai chiều. Trường lạ bỏ qua; enum lạ ⇒ "không rõ".
Ngoài khoảng hỗ trợ ⇒ ngừng liên kết và báo rõ; onsite không bị ảnh hưởng.

## 10. Thứ tự triển khai (chưa giao)

| Mã | Việc | Phụ thuộc |
|---|---|---|
| LK-01 | Nền: revision kênh, ServerId / epoch, `security_version`, nhật ký thêm trường actor | — |
| (G1) | UseCase ở Core, nhật ký thay đổi, `commandId`, `expectedVersion`, `appliedRevision`, quyền / phạm vi — nằm trong G1-00, A2, A4, A5, A6 | LK-01 |
| LK-02 | `/federation/v1`, thêm site từ xa, chỉ xem | LK-01, G1-A6, D4 |
| LK-03 | Nhận / đóng / tiếp quản báo động | LK-02 |
| LK-04 | ARM / DISARM, điều khiển | LK-03, G1-A5 |
| LK-05 | Sửa cấu hình từ xa | LK-04 |
| LK-06 | Thông báo từ trung tâm | LK-03, kênh thông báo GĐ2 |

Tệp chính LK-01: `DeviceEntities.cs`, `EfDeviceStore.cs`, `DemoDeviceCatalog.cs`, `Devices.cs`, `IdentityEntities.cs`, `EfIdentityStore.cs`,
`AuditLogEntity.cs`, migration mới (Up + Down).

## 11. Nghiệm thu

| Tình huống | Phải đạt |
|---|---|
| Onsite chặn mạng tới trung tâm từ lúc khởi động | Mọi chức năng tại chỗ chạy |
| Mất WAN tới 30 ngày rồi nối lại | Bù đủ, không trùng; không bắn SMS hàng loạt; lệnh cũ không chạy |
| Quá 30 ngày / trung tâm mất CSDL | Báo khoảng thiếu, phục hồi có throttle |
| Kill / restart từng bước ghi | Dữ liệu khớp cursor, không mất, không trùng |
| Hai giao dịch commit ngược thứ tự | Không bỏ sót |
| Snapshot khi đang phát sinh / xoá | Trung tâm khớp onsite |
| Sự kiện trễ, trùng, lệch giờ ±1 giờ | Trạng thái cũ không đè mới |
| Mất phản hồi, kill sau "đã nhận" | ≤ 1 xung trên thiết bị giả; Unknown |
| Thu hồi quyền khi phiên mở / lệnh chờ | Yêu cầu kế tiếp bị từ chối; dữ liệu ngoài phạm vi ẩn |
| Trung tâm dùng mật khẩu cũ | Không quá một lần thử cho mỗi lần cấu hình; trực ban không bị khoá |
| Hai trực ban cùng nhận / tiếp quản sau mất WAN | Một thành công, một `409`; tiếp quản có lý do |
| Khôi phục backup rồi chạy vượt cursor cũ; CSDL chép máy khác | Phát hiện lệch; không phát lại lệnh |
| Hai server thêm nhau, tự thêm mình, trùng ServerId | Không vòng lặp; từ chối trùng |
| Hai onsite cùng IP thiết bị | Không xung đột |
| Một site treo / gửi dồn | Site khác không vượt ngưỡng trễ đặt trước khi thử |
| Bản N với N−1 | Chạy hoặc từ chối rõ |
| Quét dữ liệu `fed_*` và gói API | Không có mật khẩu, link RTSP / VMS |

Chưa kiểm được ở giai đoạn này: thiết bị thật, WAN thật, tải 20 onsite, Windows Service.

## 12. Còn mở (không chặn LK-01)

- Ngưỡng gửi bù thông báo (đề xuất 10 phút), trần dung lượng nhật ký thay đổi, ngưỡng lệch giờ: chốt ở phiếu tương ứng.
- D4 (cổng, HTTPS) chặn LK-02. Q10 (license): phải kiểm tại chỗ, không phụ thuộc trung tâm.
- `ConnectionId` (`long` ở ADR 0007, thiết bị dùng `Guid`): chốt ở G1-00.
