# Thiết kế giao diện module Luật cảnh báo

> **Chưa gửi review (2026-11-24):** chủ dự án chuyển sang giao **Codex thiết kế** (phiếu `docs/tasks/LCB-05a-codex-thiet-ke-giao-dien.md`), Claude kiểm. Tiêu chí, điểm cần soi và phần đã chốt dưới đây dùng làm đầu vào thiết kế.

## Vòng 1 — kiểm **thiết kế** (trang Luật chưa có mã)

- **Người giao:** chủ dự án, 2026-11-24 ("giao việc cho codex kiểm thiết kế giao diện UI module luật báo động"). Người lập: Claude.
- **Mốc:** `main` `5f710be`; chưa commit: `docs/tasks/LCB-05-trang-luat.md` và thư mục này. Không có thay đổi mã.
- **Vật phẩm cần kiểm:**
  - **A (trọng tâm) — thiết kế chưa làm:** `docs/tasks/LCB-05-trang-luat.md` (trang Luật, hộp luật 3 tab, sao chép, sửa hàng loạt, xoá, hộp xoá kênh / camera, hộp Thử luật).
  - **B — giao diện đã làm, cùng module:** trang Thông báo, tab Danh bạ (`4f89d5c`: `Server.Ui/Pages/{NotificationsPage, ContactsPanel, ContactDialogs}.cs`, `Localization/ContactFormat.cs`) và hai hộp xoá có số luật
    (`e3664fb`: `Pages/DeviceDialogs.cs`). Chỉ xem phần người dùng thấy và thao tác, không review lại lõi.
- **Căn cứ:** `docs/Ke-hoach-luat-canh-bao.md` (chủ dự án duyệt bản 2; mục 1, 2, 3.2–3.5, 3.7, 3.8, 6) · `docs/Ke-hoach-giao-dien-server.md` (mục 2, 4, 5 — kiểu chung của Server) ·
  `docs/Kich-ban-nghiep-vu-ban-cu.md` (KB-27…32, 43, 48; L-06, 08, 12) · form cũ `D:\My Projects\Github\cms_alarm_x64\CMS\Device Properties\AlarmProperty*` và `CMS\frmCopyAlarmTo*` (**chỉ đọc**) ·
  lõi đã có: `Core/EventAlarm/**` (`RuleIssue`, `RuleField`, `RuleWarningKind`, `RuleBlock`, `RuleCatalogService`).
- **Ảnh mốc đối chiếu** (`anh/`, dữ liệu mẫu, cửa sổ 1280 × 760): `1` Thiết bị, `2` Camera, `3` Danh bạ đang che, `4` / `5` Danh bạ đã đăng nhập VI / EN, `6` hộp Người nhận, `7` hộp Xoá kênh. Chữ mờ trong ô tìm không hiện
  trên ảnh (cách chụp), ô chọn trên ảnh có viền trắng cũng do cách chụp.

### Tiêu chí nghiệm thu thiết kế
1. Người dùng CMS cũ tìm thấy mọi ô cũ ở chỗ mới, trừ phần đã chốt bỏ (LCB-05 mục 6).
2. Không có đường thao tác nào làm người dùng **tưởng luật đang bảo vệ mà thật ra không** (L-06, luật tắt, ngoài khung giờ, tham chiếu hỏng, chưa có người nhận, chưa nạp).
3. "Chưa biết" không hiện như "không có" hay "bình thường" ở mọi trạng thái mục 7.
4. Thao tác không quay lại được (xoá hẳn luật, xoá kênh kéo theo luật) nói rõ hậu quả và không bấm nhầm được.
5. Không lộ số điện thoại / email / Zalo ID cho người không có `notifications.manage`.
6. Cùng kiểu với ba trang đã có; làm được bằng control sẵn có (`UiGrid`, `FormGrid`, `StatusChip`, `TabHeader`, `DeviceDialogBase`, `AddVmsChannelsDialog`), không thêm gói.

### Điểm cần soi
1. **Đủ và đúng ô** so với kế hoạch 3.2, `AlarmRuleDraft` / `RuleActions` và form cũ; ô nào thiếu, thừa, sai giới hạn, sai mặc định (nguyên tắc: không chốt khác thì như CMS cũ).
   Chờ chủ dự án xác nhận: bỏ ô Chọn thư mục ảnh — cho ý kiến kèm.
2. **Khung giờ**: Cả ngày / Từ–đến, Từ = Đến, qua nửa đêm, "tới 06:00:00 hôm sau", trọn giây cuối; có cách nhập nào ra luật im lặng mà không báo không?
3. **Điều kiện ARM**: "theo Site …", "Chưa có site", Luôn báo — chữ có dễ hiểu nhầm không (vd tưởng Luôn báo bỏ qua cả khung giờ / bỏ qua đầu vào)? Đổi thiết bị sang site khác có được báo rõ không?
4. **Một đầu vào nhiều luật** (KB-27): nhìn danh sách có biết luật nào chạy trước, luật trùng ý không; "Sao chép" và "Đầu vào chưa có luật" có làm người dùng bỏ sót không?
5. **Cần xem lại** tách khỏi bật / tắt; "chưa kiểm được hết"; chip đếm; luật tắt có cảnh báo; nhiều cảnh báo một luật; chỉ dựa vào màu không (mù màu)?
6. **Hộp 3 tab**: lỗi ở tab đang ẩn, dấu ● đỏ, thứ tự Tab bàn phím, đóng khi chưa lưu, "vừa sửa ở nơi khác", luật bị xoá lúc đang sửa, phiên hết hạn khi bấm Lưu, mất kết nối CSDL khi lưu (không biết đã lưu chưa).
7. **Tab Người nhận**: tích kênh mà người chưa có địa chỉ; người tắt / xoá; thêm nhanh người cần quyền khác; có suy ra được số / email không?
8. **Tab Hành động**: ≤ 4 camera, preset / tour cần camera (áp cho mọi camera có hợp lý?), output của thiết bị khác / thiết bị tắt; hai ô output chưa có tác dụng thật (L6) đã ghi đủ rõ chưa?
9. **Tạo cho nhiều đầu vào, sao chép, sửa hàng loạt**: nguyên khối, tên sẽ đặt, báo lỗi theo dòng, n lớn (200 dòng); chọn nhầm "mọi thiết bị".
10. **Xoá**: xoá hẳn luật, xoá kênh kéo theo luật (người chỉ có `devices.manage` cũng làm mất luật — đã chốt L4), xoá camera.
11. **Thử luật**: có làm người dùng tưởng đã thử thiết bị thật không; đủ lý do; giờ thử theo giờ máy Server; nhiều luật cùng đầu vào; luật sửa chưa lưu.
12. **Cỡ lớn và nhỏ**: 2 000 luật, 20 000 DI, tên 200 ký tự, EN dài hơn VI, DPI 150 %, cửa sổ 1280 × 760 (thanh lệnh 4 nút + Xoá + Khác + ô tìm có tràn không).
13. **Nhất quán** giữa trang Luật và ba trang đã có (chỗ đặt nút, chip, phím, chữ, chiều cao dòng).

### Không phải lỗi (đã chốt, không báo lại nếu không có bằng chứng mới)
- Luật mới **không tích sẵn** Nhấp nháy bản đồ (chủ dự án chốt 2026-11-24), dù CMS cũ luôn nhấp nháy (KB-31).
- L1–L7 trong kế hoạch mục 6; một luật một đầu vào; luật xoá hẳn; tích kênh thiếu địa chỉ vẫn lưu và hiện "Cần xem lại"; luật không hành động là hợp lệ; lần đọc nền không chạy cả luật Luôn báo (KB-07).
- Chưa có: chọn tệp âm thanh, gửi tin, output, hình, bản đồ, ARM thật, Excel luật, nhóm người nhận.
- Đã biết, chưa sửa: dòng lưới Danh bạ cao 28 px, trang Camera 25 px (trang Camera tạo dòng trước khi tính chiều cao); trang Camera đếm "6 / 5" khi hiện mục đã xoá; hộp Xoá kênh đang gộp một số (LCB-05 mục 4 tách);
  câu báo "chưa đọc được danh mục thiết bị" khi thật ra là danh mục luật (LCB-05 thêm chữ riêng); ô "Chọn thư mục ảnh" của CMS cũ bỏ — chờ chủ dự án xác nhận.

### Kiểm chứng đã có / môi trường chạy an toàn
- `dotnet build` 0 cảnh báo, `dotnet test` 1 012/1 012 (Core 373, Infrastructure 197, Server.Ui 442).
- **Được chạy:** đọc mã, `dotnet build` / `dotnet test` mặc định với `--artifacts-path <thư mục tạm>` (bản đang chạy khoá `bin`). Test giao diện chỉ dựng form trên STA, không hiện cửa sổ.
- **Không chạy:** test PostgreSQL (`CMSNEXT_TEST_DBCONFIG`, `CMSNEXT_TEST_DEVICES_DBCONFIG` — xoá sạch `cmsnext_test_a`), app thật, thiết bị, VMS; không dừng tiến trình đang chạy. Không sửa mã, kế hoạch, phiếu; không commit.

### Cách trả kết quả
- Ghi `codex-v1.md` theo mẫu README, mã `C1.1`, `C1.2`… Mỗi mục: vị trí (mục LCB-05 hoặc tệp:dòng), kịch bản thao tác cụ thể → hậu quả, khả năng xảy ra, **đề xuất sửa cụ thể** (chữ, bố cục, hành vi).
- Mức tính theo hậu quả **nếu triển khai như mô tả**. Góp ý thẩm mỹ không có hậu quả ⇒ gom một mục P3.
- Cuối báo cáo: bảng trả lời 13 điểm cần soi (Đạt / Có mục C1.x / Chưa kiểm được) và 6 tiêu chí nghiệm thu.
