# Hồ sơ phê duyệt UI
Ngày lập 2026-12-10. Người có quyền phê duyệt: chủ dự án. Codex chỉ ghi kết quả kiểm, không tự duyệt thay.

## 1. Bằng chứng đã có
Người dùng nói trong chat “Tư vấn Dashboard Codex”: “tôi duyệt theo phong cách hybrid, thiết kế chi tiết từng giao diện để tôi duyệt”.
Kết luận: **phong cách Hybrid được duyệt**; thiết kế từng màn cần trình tiếp. Không có bằng chứng phê duyệt toàn bộ 18 màn. Quyết định V2-04 mới nhất được ghi tại mục 7.

Yêu cầu hiện tại xác nhận project CMSAlarmNext.Client mới, C# .NET 10, ưu tiên WPF/MVVM, Dark/Light, Mock, giữ Server/DB/Client cũ. Yêu cầu tạo ZIP không đồng nghĩa cho phép bắt đầu sửa code.

## 2. Ma trận màn hình
Ảnh gốc Hybrid: chưa thu được. Ma trận ban đầu được cập nhật riêng UI-05/06 theo quyết định V2-04 tại mục 7; các màn khác giữ trạng thái ghi nhận trước đó.

| ID | Màn hình | Ảnh gốc | Prototype V2 | Dark / Light | VI / EN | Quyết định chủ dự án |
|---|---|---|---|---|---|---|
| UI-01 | Đăng nhập | Thiếu | Chưa tạo | Chưa kiểm | Chưa kiểm | Pending |
| UI-02 | Main Shell | Thiếu | Chưa tạo | Chưa kiểm | Chưa kiểm | Pending |
| UI-03 | Home Launcher | Thiếu | Chưa tạo | Chưa kiểm | Chưa kiểm | Pending |
| UI-04 | Dashboard | Thiếu | Chưa tạo | Chưa kiểm | Chưa kiểm | Pending |
| UI-05 | Monitoring Center | Thiếu | V2-04 Mock | Đã render | Đã kiểm resource/render | Approved — 2026-12-11 |
| UI-06 | Chi tiết trạm | Thiếu | V2-04 Mock | Đã render | Đã kiểm resource/render | Approved — 2026-12-11 |
| UI-07 | Alarm Center | Thiếu | Chưa tạo | Chưa kiểm | Chưa kiểm | Pending |
| UI-08 | Alarm Popup | Thiếu | Chưa tạo | Chưa kiểm | Chưa kiểm | Pending |
| UI-09 | Map Center | Thiếu | Chưa tạo | Chưa kiểm | Chưa kiểm | Pending |
| UI-10 | Tổ chức & Trạm | Thiếu | Chưa tạo | Chưa kiểm | Chưa kiểm | Pending |
| UI-11 | Quản lý thiết bị | Thiếu | Chưa tạo | Chưa kiểm | Chưa kiểm | Pending |
| UI-12 | Input/Output | Thiếu | Chưa tạo | Chưa kiểm | Chưa kiểm | Pending |
| UI-13 | Lịch sử sự kiện | Thiếu | Chưa tạo | Chưa kiểm | Chưa kiểm | Pending |
| UI-14 | Thống kê & Báo cáo | Thiếu | Chưa tạo | Chưa kiểm | Chưa kiểm | Pending |
| UI-15 | Liên động & Lịch | Thiếu | Chưa tạo | Chưa kiểm | Chưa kiểm | Pending |
| UI-16 | Sức khỏe hệ thống | Thiếu | Chưa tạo | Chưa kiểm | Chưa kiểm | Pending |
| UI-17 | Người dùng & Phân quyền | Thiếu | Chưa tạo | Chưa kiểm | Chưa kiểm | Pending |
| UI-18 | Cài đặt | Thiếu | Chưa tạo | Chưa kiểm | Chưa kiểm | Pending |

Notification Center được duyệt cùng UI-02; chức năng Popup cùng UI-08. Dialog con được ghi thêm bằng chứng dưới màn cha, không mặc định được duyệt theo ảnh overview.

## 3. Checklist cho từng màn
- [ ] Phiếu và phạm vi prototype được chủ dự án duyệt.
- [ ] Có build chạy được, không chỉ ảnh minh họa.
- [ ] Screenshot thực 1920×1080, ghi DPI/theme/locale/revision/seed.
- [ ] Dark và Light được kiểm, bao gồm popup/tooltip/dialog.
- [ ] VI/EN đủ khóa, không tràn chữ, số/ngày đúng culture/timezone.
- [ ] Loading/Empty/Error/Stale/Unsupported/NoPermission được phân biệt.
- [ ] Keyboard, focus, kích thước nhỏ, scroll và DPI được kiểm.
- [ ] Nghiệp vụ, scope, Unknown, command và drill-down đúng.
- [ ] Mock isolation, disposal và test liên quan đạt.
- [ ] Known issues và phần chưa kiểm được ghi rõ.
- [ ] Chủ dự án có quyết định bằng văn bản kèm phiên bản, ngày và phạm vi.

## 4. Mẫu ghi nhận (để trống, không phải phê duyệt)
- UI ID / revision:
- Đường dẫn ảnh Dark / Light:
- Build / môi trường / DPI / locale:
- Test report:
- Người duyệt:
- Ngày duyệt:
- Quyết định: Pending | Approved | Approved with conditions | Rejected.
- Điều kiện / sửa đổi:
- Phạm vi cho phép tiếp:
- Nguồn xác nhận (tin nhắn/phiếu):

Nếu sửa layout hoặc hành vi đáng kể sau duyệt, tạo revision và trình lại; không ghi đè bằng chứng cũ.

## 5. Quyết định còn mở
| Mã | Câu hỏi / phần thiếu | Cách xử lý trước khi có quyết định |
|---|---|---|
| Q01 | Ảnh Hybrid gốc cuối cùng là những ảnh nào? | Giữ danh mục thiếu; prototype theo chữ chỉ sau duyệt phiếu |
| Q02 | Light palette, kích thước chuẩn và bố cục chi tiết | Baseline trong DESIGN_SYSTEM để duyệt, chưa Approved |
| Q03 | 5 mức Priority ánh xạ nhãn/màu nghiệp vụ nào? | Giữ P0…P4, P4 cao nhất |
| Q04 | Cần quy trình 5 bước hay 3 state thực có? | Không sửa Server; dùng New/Acknowledged/Closed theo contract |
| Q05 | Organization/Line/sensor, admin, stats có API nào? | Khảo sát, Unsupported nếu thiếu |
| Q06 | Tách tab ra màn hình khác, default page theo role | Đề xuất, duyệt theo pha; không chặn P1 |
| Q07 | Map/media provider, export library và license | Chỉ Mock, kiểm license và lifecycle trước chọn |
| Q08 | SLO, số camera, thời lượng soak, chính sách âm thanh | Đo và duyệt; không tự cam kết hiệu năng |

## 6. Cổng bắt buộc
P0 lập phiếu → chủ dự án duyệt → P1 Mock UI-01…UI-04 → **dừng chủ dự án duyệt** → các pha tiếp. Chỉ UI được duyệt không cấp quyền thao tác dữ liệu/thiết bị thật; tích hợp Real có phạm vi riêng.

## 7. Chủ dự án duyệt V2-04 — 2026-12-11
- Nguồn xác nhận trong chat: “Duyệt giao diện V2-04, commit các thay đổi.”
- Quyết định: **Approved** cho giao diện UI-05/06 bản Mock V2-04 theo Q1–Q6; cho phép commit các thay đổi V2-04.
- Bằng chứng: 52 ảnh `docs/ui-preview/client-v2/p2/20-*`, `21-*`; manifest `docs/ui-preview/client-v2/p1/manifest.json`; báo cáo `docs/client-v2/TEST_REPORT.md` (build 0 warning/error, 121 test đạt).
- Giới hạn còn nguyên: chưa kiểm DPI thực/hai màn hình, thao tác cửa sổ thật, thiết bị/Server/DB thật; review độc lập Claude còn chờ. Các tab Unsupported và Notification V2-05 không được coi là đã triển khai.
## 8. Chủ dự án duyệt V2-04C — 2026-12-12
- Nguồn xác nhận trong chat: “Duyệt giao diện và dữ liệu Mock mới, commit các thay đổi.”
- **Approved**: màu trạng thái Giám sát (thẻ/danh sách/cây), chấm Offline xám và Mock mặc định đủ bốn trường hợp ST-01…ST-04. Chỉ ST-03 có vụ mở khi khởi động; ALARM vẫn ưu tiên khi còn vụ chưa đóng.
- Bằng chứng: 12 ảnh `docs/ui-preview/client-v2/p2/23-monitoring-default-*`, build 0 warning/error, 132 test đạt (98 Presentation, 33 Services, 1 WPF). Bộ ảnh 23-* thay thế ảnh thử 22-* làm bằng chứng dữ liệu mặc định.
- Cho phép commit; chưa yêu cầu push. Review độc lập Claude, DPI thực/cửa sổ thật và thiết bị thật còn chờ.