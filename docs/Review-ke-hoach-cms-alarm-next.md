# Review kế hoạch CMS Alarm Next — đối chiếu mục đích và chức năng bản hiện tại

> Ngày: 2026-11-20 · Người review: Claude · Phạm vi: 4 tài liệu trong `docs/`
> ([Tư vấn](lich-su/Tu-van-CMS-Next-kien-truc.md), [Kế hoạch GĐ0](lich-su/Ke-hoach-cms-alarm-next-giai-doan-0.md),
> [Cấu trúc dự án](Cau-truc-du-an-cms-alarm-next.md), [Cấu trúc Server](Cau-truc-Server-chi-tiet.md))
> Căn cứ đối chiếu: yêu cầu của chủ dự án trong trao đổi + code thật của `cms_alarm_x64` (chỉ đọc).

---

## 1. Kết luận nhanh

| | Đánh giá |
|---|---|
| Kiến trúc lõi (xử lý sự kiện, vụ báo động, kết nối thiết bị) | **Đúng hướng**, bám mục đích |
| Tính nhất quán giữa các tài liệu | **Chưa đạt** — quyết định thay đổi nhiều lần trong trao đổi, tài liệu cũ chưa cập nhật hết (mục 3) |
| Độ phủ chức năng so với bản hiện tại | **Thiếu** — 12 module chưa có chỗ cho thẻ/đầu đọc, SMS điều khiển, bảng LED, tích hợp ngoài, license… (mục 4) |
| Phạm vi phát hành đầu tiên (bản thay được CMS cũ) | **Chưa có** — đây là lỗ hổng lớn nhất (mục 5) |
| Kế hoạch giai đoạn 0 | **Lệch** với ưu tiên hiện tại "dựng cấu trúc trước" (mục 3) |

## 2. Đối chiếu với mục đích của chủ dự án

| # | Mục đích (theo trao đổi) | Kế hoạch đáp ứng | Đánh giá |
|---|---|---|---|
| M1 | Project mới, tách server / client / web / app | Server .NET 10, WPF, web Node.js BFF, app Flutter | Đạt |
| M2 | Code hiện tại không bị ảnh hưởng | Repo riêng `cms-alarm-next`, chỉ đọc repo cũ, cổng mạng khác để chạy song song | Đạt |
| M3 | Tận dụng kết nối thiết bị hiện có | Adapter `IDeviceSource` + DLL SilverSea; đã thử nạp trên .NET 10 | Đạt về hướng; **chưa chạy thật** |
| M4 | Thêm thiết bị IO nhanh hơn | Mục 7b tư vấn: hồ sơ thiết bị, dò tự động, walk test, sửa hàng loạt, luật theo chính sách | Đạt về ý tưởng; **chưa vào tài liệu cấu trúc** (không rõ hồ sơ thiết bị nằm ở đâu, ai đọc) |
| M5 | Tập trung ADAM-6060 | Việc B/B4 kế hoạch GĐ0 | Đạt, nhưng đang **hoãn** |
| M6 | Dựng cấu trúc trước, chưa chi tiết | Tài liệu cấu trúc chung + Server | Một phần — kế hoạch GĐ0 vẫn chủ yếu là thử nghiệm |
| M7 | Server quản lý kết nối và xử lý toàn bộ | Đề xuất Edge nhúng (`Embedded`) | **Chưa chốt** — tài liệu tư vấn vẫn mô tả Edge tách riêng |
| M8 | Cấu trúc không rườm rà (hỏi vì sao cần Domain/Application) | Đề xuất phương án B (Core + Infrastructure + Server) | **Chưa chốt** — tài liệu Server vẫn 4 lớp |
| M9 | Hiểu triển khai thực tế | Đã trả lời trong trao đổi (thành phần, cổng, bộ cài, vận hành) | **Chưa ghi vào tài liệu** |

## 3. Mâu thuẫn giữa các tài liệu

| # | Chỗ | Mâu thuẫn | Đề xuất |
|---|---|---|---|
| C1 | Tư vấn §3, §3.1, §3.4 | Edge là tiến trình riêng, luôn qua MQTT — ngược đề xuất Edge nhúng | Sau khi chốt M7: thêm ghi chú "đã thay" như §3.6, §4 |
| C2 | Tư vấn §6 Lộ trình | GĐ1 "Web trực ban" — nay WPF là client chính | Sửa lộ trình theo mục 5 dưới đây |
| C3 | Kế hoạch GĐ0 — Việc A | Danh sách project cũ: `Edge.Contracts` (tài liệu cấu trúc gọi `Contracts`), multi-target `net48`, không có Desktop/web/mobile | Việc A trỏ sang tài liệu cấu trúc (đã có ghi chú) — nên **viết lại** Việc A cho gọn |
| C4 | Kế hoạch GĐ0 — Việc C | Thử phát video trên **trình duyệt** là rủi ro chính khi web là client trực ban; nay WPF phát bằng mpv/VMS Core | Hạ xuống "tuỳ chọn, khi làm web xem camera" |
| C5 | Cấu trúc chung §2 | `Edge.Host` bắt buộc; Server `net10.0` | Nếu chốt Edge nhúng: `Edge.Host` chỉ cho chế độ Remote (tạo sau), Server `net10.0-windows` |
| C6 | Cấu trúc Server §2 | 4 project Domain/Application/Infrastructure/Server | Nếu chốt phương án B: gộp Domain + Application thành `Core` |
| C7 | Cấu trúc chung §2 tests | `Edge.Core.Tests`; Kế hoạch GĐ0 gọi `Edge.Tests` | Thống nhất `Edge.Core.Tests` |
| C8 | Nhiều nơi | Câu hỏi chờ chốt nằm rải ở 4 tài liệu | Gom vào **một danh sách quyết định** (mục 6) và ghi ADR khi chốt |

## 4. Kiểm kê chức năng bản hiện tại → module bản mới

Nguồn: sidebar `CMS_MainForm`, các form `He thong/`, `Du Lieu/`, `Bao Cao/`, tab `frmOption`, `RESTServer.cs`, cờ `enable*` trong `Configuration`.

| Chức năng bản cũ | Nơi trong code cũ | Module bản mới | Trạng thái trong kế hoạch |
|---|---|---|---|
| Người dùng, đổi mật khẩu, đăng nhập | `frmUsers`, `frmLogin` | Identity | Có |
| Cấu hình hệ thống: Station → Line → Device → IO → Alarm | `frmSystemConfiguration` | Sites, Devices, Zones, Alarms | Có. **`Station` (có địa chỉ) ánh xạ sang Site hay Area?** — cần xem dữ liệu khách |
| Luật báo động: ưu tiên, lịch, rearm, âm thanh, email/SMS/Zalo, chụp ảnh, preset/tour, bật output, giữ output, thời gian output tối thiểu, điều khiển đèn | `Alarm.cs`, `AlarmProperty` | Alarms (Rules) + Notifications + Video | Có ý; **chưa liệt kê các hành động tự động** (preset/tour, giữ output, tự tắt còi, rearm) |
| ARM/DISARM toàn hệ thống + lịch ARM | `StaticPool.SystemArming`, `CMS_MainForm:409` | Arming (theo khu vực) | Có (cải tiến) |
| Tạm dừng báo động từng đầu vào (`IsReadyForAlarm`) | `/pausealarm`, menu | Zones (bypass) | Có |
| Xử lý sự kiện (Cách xử lý / Tình trạng) | `frmEventSolution` | Alarms (vòng đời) | Có (cải tiến) |
| Danh sách sự kiện, trạng thái cảnh báo | sidebar | Events, Alarms | Có |
| **Quản lý thẻ + đầu đọc thẻ** (Honeywell, SOYAL): bật/tắt báo động bằng thẻ, loại thẻ, IO "điều khiển bằng thẻ" | `frmCard*`, `frmReader*`, `StartCardReader`, `CardType` | — | **THIẾU** → đề xuất module `Credentials` (thẻ, đầu đọc, quyền ARM/DISARM theo khu vực) |
| **Bật/tắt báo động bằng tin nhắn SMS** | tuỳ chọn `frmOption` | — | **THIẾU** → kênh SMS **vào** (lệnh có xác thực số điện thoại + PIN) trong Arming |
| Thiết bị GSM gửi SMS (modem, Sam4Q, cân tải nhiều modem) | `frmSMSDevice`, `GSM/` | Notifications | Có kênh SMS; **chưa có quản lý modem** |
| **Bảng LED** hiển thị trạng thái đầu vào | `frmLedBoard`, `frmLedDevice`, `CheckIOToSendBoardLed` | — | **THIẾU** → thiết bị đầu ra hiển thị (driver trong Edge) |
| **Server điều khiển đèn** (`LightZoneIndex`) | `SendSignalToLightControlServer` | — | **THIẾU** → module `Integrations` |
| **Hệ thống BDTT** (SignalR ra ngoài) | `_hub`, `BDTTObject` | — | **THIẾU** → `Integrations` |
| **Đẩy báo động ra MQTT broker ngoài** | `mqttServerInfo`, `SendMessageToMqttServer` | — | **THIẾU** → `Integrations` |
| **REST API cho bên thứ ba**: `/system/arm`, `/system/disarm`, `/system/status`, `/system/sensors`, `/setoutput`, `/devices`, `/users`, `/pausealarm` | `RESTServer.cs` (cổng 6001) | — | **THIẾU** → cần biết có đối tác nào đang gọi; nếu có: lớp tương thích trong `Integrations` |
| Sơ đồ ảnh, icon vùng, hàng rào | `MapControl`, `tblMapFence` | Maps | Có |
| **Bản đồ Google (GMap)** | `GoogleMapProperty`, `enableGoogleMap` | Maps | **Chưa ghi** — thêm bản đồ địa lý (toạ độ địa điểm/vùng) |
| Camera: VMS Pro, VMS Core chuyển tiếp, PTZ, video wall, view đã lưu, luồng chính/phụ, chụp ảnh, màn hình camera riêng, ảnh & video sự kiện (mpv) | `Video/`, `frmVideoWall` | Video (Server) + **WPF** | Có ở mức module; **phần lớn là chức năng client WPF** — chưa có danh sách phạm vi WPF |
| Báo cáo, thống kê, nhật ký, **báo cáo B01** | `Bao Cao/` | Reports, Audit | Có; **B01 cần mẫu cụ thể** |
| Dọn dữ liệu, sao lưu/khôi phục | `DeleteOldData`, `DatabaseBackupHelper` | Workers | Có |
| **Đăng ký / license** | `Register`, `SilverSea.Registration` | — | **THIẾU** → module `Licensing` (đã nêu là câu hỏi mở) |
| Tự đăng nhập, tự khởi động lại hằng ngày, chạy cùng Windows, thu nhỏ | `frmOption` | WPF settings / Server service | Tự khởi động lại hằng ngày **không cần** với Windows Service — ghi rõ là bỏ |
| Nhiều máy Server–Client đồng bộ qua MQTT | `PublishCmsAlarm` | Thay bằng API + SignalR | Có |
| Biến thể OEM **ICT** (chỉ ghi sự kiện khi đầu vào có luật) | `StaticPool.oemInfo == "ICT"` | — | **THIẾU** → hỏi còn khách ICT không; nếu còn: cấu hình theo địa điểm, không phải nhánh OEM trong code |
| Thiết bị đặc thù: Redscan (radar, toạ độ), EBS/OSM (cảm biến không dây), DVR HuperLab, Genio, RISCO (partition), Dahua (đang tắt) | `Redscan.cs`, `OSM_*`, … | Edge drivers | Có trong danh sách chép; **`DriverSignal` chỉ mô tả DI/DO** — radar/không dây/tủ có partition cần kiểu tín hiệu khác (sự kiện tủ, toạ độ, pin yếu) |
| Song ngữ VI/EN | `StaticPool.L`, resx | 3 bộ i18n | Có |

**Tổng:** 9 chức năng bản cũ **chưa có chỗ** trong kế hoạch (thẻ/đầu đọc, SMS điều khiển, modem GSM, bảng LED, điều khiển đèn, BDTT,
MQTT ngoài, REST bên thứ ba, license) + 3 chỗ **mờ** (Station, B01, OEM ICT). Đề xuất thêm 3 module: `Credentials`, `Integrations`, `Licensing`.

## 5. Lỗ hổng lớn nhất: chưa định nghĩa "bản 1.0 thay được CMS cũ"

Kế hoạch có lộ trình kỹ thuật nhưng chưa có **phạm vi phát hành đầu tiên**. Hệ quả: không biết khi nào chuyển được khách đầu tiên,
dễ làm dàn trải 4 công nghệ (C#, WPF, Node.js, Flutter) cùng lúc.

Đề xuất lộ trình mới theo mục đích:

| Giai đoạn | Nội dung | Kết quả |
|---|---|---|
| GĐ0 — Khung | Repo, solution, quy tắc phụ thuộc, build, ADR (đúng ưu tiên "cấu trúc trước") | Build xanh, khung rỗng chạy được |
| GĐ1 — Lõi + ADAM-6060 | Server (Edge nhúng, driver ADAM-6060), sự kiện → vụ báo động, ARM/DISARM, WPF: cây thiết bị, walk test, hàng đợi báo động | Chạy thật một bàn thử ADAM-6060 |
| GĐ2 — **Ngang bằng bản cũ cho khách ADAM** | Thông báo (SMS/Email/Zalo), camera VMS, sơ đồ, báo cáo, thẻ/đầu đọc nếu khách dùng, Migrator | **Chuyển khách đầu tiên** |
| GĐ3 — Driver còn lại | VHB, Korenix, Lilin, RISCO, Genio… theo nhu cầu khách | Mở rộng khách |
| GĐ4 — Web + app | Web Node.js (xem từ xa, quản trị nhẹ), app Flutter + push, truy cập từ xa | |
| GĐ5 — Trung tâm dịch vụ | Edge Remote, SIA DC-09/Contact ID, đa khách hàng đầy đủ | |

Điểm khác so với lộ trình cũ: web/app **lùi** sau khi WPF + Server thay được bản cũ; driver mở rộng theo khách thay vì làm hết một lúc.

## 6. Danh sách quyết định còn mở (gom một chỗ)

| # | Quyết định | Đề xuất | Ảnh hưởng nếu chưa chốt |
|---|---|---|---|
| Q1 | Edge nhúng trong Server, tách khi cần | **Đã chốt 2026-11-20**: 6 vai trò; Server kết nối trực tiếp ADAM, **bỏ** chế độ tách riêng | Chặn cấu trúc Server, project Edge.Host |
| Q2 | Số project Server: 4 lớp hay 3 (Core/Infrastructure/Server) | **Đã chốt 2026-11-20**: 3 project | — |
| Q3 | Xử lý tuần tự theo site (SiteProcessor) | Đồng ý | Chặn thiết kế pipeline GĐ1 |
| Q4 | Module = thư mục hay project | **Đã chốt 2026-11-20**: thư mục (vai trò/module là thư mục trong Core, Infrastructure) | — |
| Q5 | web/mobile chung repo | **Đã chốt 2026-11-20**: chung repo | — |
| Q6 | Khung web: Fastify + React hay Next.js | **Đã chốt 2026-11-20**: Fastify (BFF) + React/Vite | — |
| Q7 | Phạm vi bản 1.0 (mục 5) và khách chuyển đầu tiên | Khách dùng ADAM | Chặn GĐ2 |
| Q8 | Có đối tác gọi REST API cũ (cổng 6001), BDTT, MQTT ngoài, điều khiển đèn không? | Kiểm danh sách khách | Quyết định có cần lớp tương thích |
| Q9 | Thẻ/đầu đọc, SMS điều khiển, bảng LED, OEM ICT còn khách dùng không? | Kiểm danh sách khách | Quyết định phạm vi GĐ2 |
| Q10 | License bản mới | Chưa có đề xuất — cần ý chủ dự án | Chặn phát hành |
| Q11 | App truy cập Server từ xa: mở cổng / VPN / relay cloud | Chưa đề xuất — phụ thuộc mô hình kinh doanh | Chặn GĐ4 |
| Q12 | `Station` cũ là Site hay Area | Xem dữ liệu 1–2 khách thật | Chặn Migrator |

## 7. Việc đề xuất làm tiếp (sau khi chủ dự án duyệt)

1. Chốt Q1–Q5 → sửa tài liệu cấu trúc + ghi ADR; đánh dấu các mục đã thay trong tài liệu tư vấn (C1, C2, C5, C6, C7).
2. Viết lại kế hoạch GĐ0 chỉ còn "dựng khung" (C3, C4); chuyển Việc B (ADAM-6060) sang GĐ1.
3. Thêm 3 module `Credentials`, `Integrations`, `Licensing` vào cấu trúc Server; mở rộng `DriverSignal` ngoài DI/DO (C mục 4).
4. Ghi tài liệu triển khai thực tế (`docs/Trien-khai-thuc-te.md`) từ nội dung đã trao đổi (M9).
5. Lập **bảng chức năng ngang bằng** (mục 4) thành checklist nghiệm thu bản 1.0 sau khi có câu trả lời Q7–Q9.
