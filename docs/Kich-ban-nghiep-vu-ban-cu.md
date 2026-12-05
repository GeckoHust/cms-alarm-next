# Kịch bản nghiệp vụ của bản cũ (CMS Alarm WinForms)

> Phiếu: `docs/tasks/G1-D-kich-ban-nghiep-vu-ban-cu.md` · Ngày: 2026-11-20 · Người viết: Claude (chỉ đọc code, không chạy bản cũ)
> Nguồn: `D:\My Projects\Github\cms_alarm_x64` — cây làm việc hiện tại (HEAD `1684079` + 30 tệp đang sửa chưa commit).
> Đường dẫn trích dẫn tính từ thư mục `CMS/` của repo cũ; `MainForm` = `He thong/CMS_MainForm.cs`.
> **Mục đích:** đầu vào cho rule engine bản mới (G1-A3) — mỗi kịch bản là một test tiềm năng.

Cột **Bản mới**: **Giữ** (test phải cho cùng kết quả) · **Đổi** (cố ý khác, có lý do) · **Bỏ** · **[Cần hỏi]** (chủ dự án quyết).

---

## 1. Khái niệm bản cũ → bản mới

| Bản cũ | Ý nghĩa trong code | Bản mới |
|---|---|---|
| `Station` | Nhóm Line (có địa chỉ) | Site hoặc Area — Q12 |
| `Line` | Một kết nối (COM / IP) | `Connection` |
| `Device` (`NodeID`, `DeviceModel`) | Thiết bị trên Line | `Device` / `NodeDefinition` |
| `InputOutput` (`IOType` 0 = vào, 1 = ra) | Kênh vật lý | `Point` |
| `NormalState` (0/1) | Trạng thái bình thường của kênh | Thuộc `Zone` / ánh xạ Point → Zone |
| `Deactive` | Kênh bị tắt: **không ghi sự kiện, không báo động** | Xem KB-04, KB-24 |
| `IsReadyForAlarm = false` | "Tạm dừng báo động" (bypass): **vẫn ghi sự kiện**, không hành động | `Bypass` của Zone |
| `Alarm` | **Luật** gắn 1 đầu vào: ưu tiên 0–3, rearm (giây), lịch giờ, bộ hành động | Rule / chính sách (G1-A3) |
| `StaticPool.SystemArming` | **Một** trạng thái ARM cho toàn hệ thống | ARM theo khu vực (`Area`) |
| `isArmBychedule` | Lịch ARM toàn hệ thống đang có hiệu lực | Lịch đóng/mở theo khu vực |
| Loại sự kiện | Chuỗi đã dịch: "Báo động"/`IN_ALARM`, "Kết thúc báo động"/`IN_NORMAL`, "Bật còi đèn"/`OUT_CONTROL`, "Tắt còi đèn"/`OUT_NORMAL`, "Bất thường khi khởi động" (`StaticPool.cs:75-82`) | Mã sự kiện chuẩn (Contact ID) |

## 2. Kịch bản

### A. Thay đổi trạng thái đầu vào / đầu ra

| Mã | Cho trước | Khi | Thì (bản cũ) | Nguồn | Bản mới |
|---|---|---|---|---|---|
| KB-01 | Máy Server, đã qua lần đọc nền, đầu vào không `Deactive` | Trạng thái đầu vào đổi | Ghi `tblEvent`: "Báo động" nếu khác `NormalState`, "Kết thúc báo động" nếu về `NormalState`; kèm `SystemState` (đang ARM hay không) | `MainForm:690-735` | Giữ (dùng mã chuẩn thay chuỗi dịch) |
| KB-02 | Như KB-01, hệ thống **đang DISARM** | Đầu vào chuyển bất thường | **Vẫn ghi** sự kiện "Báo động" (SystemState = false) nhưng **không** hành động nào | `MainForm:741` | Đổi: ghi là sự kiện thường, không gọi là "Báo động" khi DISARM (trừ vùng 24 giờ / cháy — bản cũ không có khái niệm này) |
| KB-03 | Hệ thống ARM | Đầu vào chuyển bất thường | Gọi `ProcessInput` → hành động theo luật (mục E) | `MainForm:741-743` | Giữ, theo loại vùng |
| KB-04 | Đầu vào `Deactive = true` | Trạng thái đổi | Chỉ cập nhật `CurrentState` (và bảng LED); **không ghi sự kiện, không hành động** | `MainForm:711` | Giữ ý nghĩa "tắt hẳn kênh" |
| KB-05 | Đầu ra không `Deactive` | Trạng thái đầu ra đổi | Ghi sự kiện "Bật còi đèn" / "Tắt còi đèn"; đổi icon đầu ra trên sơ đồ | `MainForm:777-830` | Giữ |
| KB-06 | Đầu vào về `NormalState` khi đang ARM | — | Không tắt còi / output; chỉ làm mới bản đồ Google và gửi MQTT ngoài trạng thái "Normal" | `MainForm:1086-1100` | Giữ "phục hồi không tự tắt còi"; đổi: phục hồi gắn vào vụ báo động gốc |

### B. Lần đọc nền, kết nối lại

| Mã | Cho trước | Khi | Thì (bản cũ) | Nguồn | Bản mới |
|---|---|---|---|---|---|
| KB-07 | Server vừa khởi động | Lần đọc **đầu tiên** của một thiết bị | Chỉ ghi nhận trạng thái thật; đầu vào đang bất thường (và không `Deactive`) → sự kiện "Bất thường khi khởi động", **không** hú còi, không hành động; đầu ra chỉ ghi nhận, không sinh "Bật/Tắt còi đèn" | `MainForm:613-654`, `681` | Giữ |
| KB-08 | Thiết bị đã có lần đọc nền, sau đó **mất kết nối rồi kết nối lại** | Đầu vào đổi trong lúc mất kết nối | **Báo động như thay đổi thường** (lần đọc nền chỉ một lần mỗi lần chạy — chú thích tại `MainForm:608-609`) | `MainForm:606-611` | **Giữ — nhưng lệch hợp đồng G1-00** (ADR 0007 ghi "lần đọc nền sau mỗi lần kết nối lại"). Xem mục 5 |
| KB-09 | Một Line mất kết nối | Mỗi 5 giây | `Stop()` rồi `Start()` lại mọi Line mất kết nối — không backoff, không jitter | `MainForm:4183-4230`, `Designer:794-795` | Đổi: backoff 1→30 s + jitter (G1-B2) |
| KB-10 | Thiết bị mất kết nối | — | Chỉ đổi icon cây thiết bị (`Line.IsConnected` + `IsRunning`), log lỗi; **không** sinh sự kiện / báo động | `Objects/Line.cs:436-470`, `MainForm:583-605` | Đổi: sự kiện mất kết nối (mã 350) có debounce, cần xử lý |

### C. ARM / DISARM

| Mã | Cho trước | Khi | Thì (bản cũ) | Nguồn | Bản mới |
|---|---|---|---|---|---|
| KB-11 | Có người dùng đăng nhập | Bấm ARM tay | `SystemArming = true`, **tắt lịch ARM** (`isArmBychedule = false`); **không kiểm** đầu vào đang mở | `MainForm:2976-2985`, `2998-3070` | Đổi: kiểm "sẵn sàng" (vùng mở → từ chối hoặc ARM kèm bypass có ghi nhật ký) |
| KB-12 | Chưa đăng nhập | Bấm ARM / DISARM tay | Từ chối, hiện thông báo | `MainForm:2978-2981`, `2990-2993` | Giữ (quyền theo phạm vi) |
| KB-13 | Đang ARM | Bấm DISARM tay | `SystemArming = false`, tắt lịch ARM, nhả output (KB-28), dừng âm thanh, dừng nhấp nháy sơ đồ / camera, xoá giữ báo động hàng rào | `MainForm:3010-3028` | Giữ, theo khu vực |
| KB-14 | Mới khởi động (`isArmBychedule = true` mặc định) | Mỗi giây | Trong khung giờ `systemArmSchedule` "HH:mm:ss;HH:mm:ss" → ARM, ngoài khung → DISARM; khung qua nửa đêm được hỗ trợ; bắt đầu = kết thúc → bỏ qua lịch | `MainForm:2974`, `3122-3172`, `3292`, `410` | Giữ ý tưởng, đổi: lịch theo khu vực, theo ngày trong tuần |
| KB-15 | Lịch ARM chuyển DISARM | — | Chỉ đổi cờ + nút; **không** nhả output, **không** dừng âm thanh (khác DISARM tay) | `MainForm:3108-3120`, `3160-3166` | Đổi: DISARM bằng mọi đường cùng một xử lý |
| KB-16 | Người dùng đã ARM/DISARM tay (hoặc bằng SMS) | — | Lịch ARM **bị tắt tới khi khởi động lại app** hoặc nhận SMS `SCHEDULE_ON` | `MainForm:2983`, `2995`, `2480-2490` | [Cần hỏi] Q-D1 |
| KB-17 | `allowArmDisArmBySMS`, số gửi nằm trong danh sách | SMS = nội dung ARM đã cấu hình | Kiểm **mọi** đầu vào sẵn sàng (không `Deactive`, không tạm dừng, đang bình thường); đạt → ARM, tắt lịch, **đặt `Deactive = false` cho mọi đầu vào và mọi luật rồi lưu CSDL**, trả SMS "DA BAT BAO DONG"; không đạt → trả "KHONG BAT DUOC BAO DONG. KIEM TRA - <tên>" | `MainForm:2364-2412` | Đổi: không sửa cấu hình kênh/luật khi ARM. [Cần hỏi] Q-D2 |
| KB-18 | Như KB-17 | SMS = nội dung DISARM | DISARM, tắt lịch, nhả mọi output, dừng âm thanh, **đặt `Deactive = true` cho mọi đầu vào và mọi luật, lưu CSDL**, trả "DA TAT BAO DONG" | `MainForm:2413-2470` | Đổi (như KB-17). Hệ quả bản cũ: sau DISARM bằng SMS, ARM tay **không** bật lại kênh → không còn sự kiện — xem L-03 |
| KB-19 | Như KB-17 | SMS `SCHEDULE_ON` / `SCHEDULE_OFF` | Bật / tắt lịch ARM | `MainForm:2478-2491` | Giữ ý tưởng nếu khách dùng (Q9) |
| KB-20 | Số không có trong danh sách / tắt tính năng | Nhận SMS | Chỉ ghi log | `MainForm:2492-2503` | Giữ |
| KB-21 | Thẻ loại `EnableAlarm` | Quẹt thẻ (máy Server) | Mọi đầu vào có `ControlByCard`: `Deactive = false` (lưu CSDL) + ARM tay (cần có người đăng nhập); mọi luật có `ControlByCard`: bật lại | `MainForm:2782-2900` | [Cần hỏi] Q9 — nếu giữ: ARM khu vực gắn đầu đọc, không sửa cấu hình |
| KB-22 | Thẻ loại `DisableAlarm` | Quẹt thẻ | Đầu vào `ControlByCard`: `Deactive = true` + DISARM tay + nhả output; luật `ControlByCard`: tắt | `MainForm:2810-2840` | Như KB-21 |
| KB-23 | Thẻ loại `AllRole` | Quẹt thẻ | **Đảo** `Deactive` từng đầu vào / luật `ControlByCard` riêng lẻ, đảo ARM/DISARM hệ thống | `MainForm:2829-2845` | Như KB-21 |
| KB-24 | Thẻ không có trong danh sách | Quẹt thẻ | Chỉ ghi log "thẻ không xác định" | `MainForm:2730-2760` | Giữ |
| KB-25 | REST `/system/arm` hoặc `/system/disarm` (cổng 6001) với `userName` / `password` đúng | Gọi API | Đổi `SystemArming` qua `AlarmService`; **không** kiểm sẵn sàng, **không** nhả output / dừng âm thanh khi DISARM, **không** tắt lịch ARM | `RESTServer.cs:258-363`, `AlarmService.cs:31-45`, `MainForm:532-541` | Đổi; nếu có đối tác dùng → lớp tương thích (Q8). Xem L-05 |
| KB-26 | Tủ Genio / EBS (CPX, AvaPro), RISCO | Người dùng ARM/DISARM **thiết bị** trên cây / form giám sát | Gửi lệnh ARM/DISARM tới tủ; **độc lập** với `SystemArming` | `MainForm:4670-4710`, `Objects/Line.cs:417-432` | Đổi: tủ báo động ánh xạ vào trạng thái ARM khu vực (GĐ3) |

### D. Chọn luật khi đầu vào báo động

| Mã | Cho trước | Khi | Thì (bản cũ) | Nguồn | Bản mới |
|---|---|---|---|---|---|
| KB-27 | Đầu vào có nhiều luật | Đầu vào báo động khi ARM | Lấy mọi luật của đầu vào **không `Deactive`**, qua kiểm rearm + lịch (KB-28, KB-29), sắp **ưu tiên cao trước** (số `AlarmPriority` lớn trước, 0–3); chạy hành động **từng luật** theo thứ tự đó | `MainForm:1211-1262`, `898`, `Objects/AlarmCollection.cs:76-90` | Đổi: chính sách theo loại vùng + ghi đè; giữ thứ tự ưu tiên |
| KB-28 | Luật vừa kích hoạt lúc T | Đầu vào báo động lại lúc T + t, t ≤ `RearmInterval` (giây, mặc định 5) | Luật **bị bỏ qua** (chống lặp) — rearm tính **theo luật**, lưu trong bộ nhớ (mất khi khởi động lại) | `MainForm:1222-1225`, `1251` | Đổi: gộp vào vụ báo động đang mở thay vì bỏ |
| KB-29 | Luật có lịch "HH:mm:ss;HH:mm:ss" | Đầu vào báo động | Chỉ kích hoạt trong khung giờ (khung qua nửa đêm được hỗ trợ). **Lịch rỗng hoặc bắt đầu = kết thúc → luật không bao giờ kích hoạt** | `MainForm:1228-1253` | [Cần hỏi] Q-D3 (bắt đầu = kết thúc nên là "cả ngày"?) |
| KB-30 | Form sửa luật mở một luật có lịch rỗng / sai | Lưu lại | Lịch thành "00:00:00;00:00:00" → luật **im lặng vĩnh viễn**; luật mới mặc định 00:00:00–23:59:59 | `Device Properties/AlarmProperty.cs:174-192`, `AlarmProperty.Designer.cs:434,442` | Bỏ hành vi này (L-06) |

### E. Hành động khi báo động (theo từng luật, đang ARM, đầu vào không tạm dừng)

| Mã | Hành động | Điều kiện / chi tiết bản cũ | Máy chạy | Nguồn | Bản mới |
|---|---|---|---|---|---|
| KB-31 | Nhảy tới sơ đồ / bản đồ Google có đầu vào | **Luôn** làm (cờ `GotoMap` của luật bị bỏ qua — điều kiện đã comment) | Server + Client | `MainForm:900-910` | Đổi (`Ke-hoach-ban-do.md` 3.5, duyệt 2026-11-25): chỉ luật có tích "Nhấp nháy và nhảy tới bản đồ"; chỉ báo động mới / vừa tăng ưu tiên; không nhảy khi đang sửa bản đồ; tuỳ chọn "Tự chuyển khi báo động" theo máy (MAP-06) |
| KB-32 | Nhấp nháy sơ đồ | `mapFlashingTime` giây (mặc định 60) | Server + Client | `MainForm:896`, `Configuration.cs:230` | Giữ |
| KB-33 | Phát âm thanh | Nếu `PlaySound`; thời lượng phát = `mapFlashTime` hiểu là **giây** trong khi biến tính theo 100 ms → âm thanh dài **gấp 10 lần** thời gian nhấp nháy (60 s → 600 s) | Server + Client | `MainForm:922-930`, `Configuration.cs:4543-4560` | [Cần hỏi] Q-D5 — nghi lỗi L-07 |
| KB-34 | Gửi sự kiện tới hệ thống BDTT (SignalR) | Nếu bật BDTT | Server + Client | `MainForm:917-920` | Theo Q8 |
| KB-35 | Chụp ảnh / gọi preset / ghi clip | Nếu `TakeSnapshot` hoặc `GoToPreset > 0` | Ảnh/clip chỉ Server | `MainForm:933-938` | Giữ (vai trò Media) |
| KB-36 | Đẩy MQTT ra broker ngoài (JSON: thời điểm, tên vùng, "Alarm", camera, ảnh base64) | Nếu bật | Server + Client | `MainForm:942-990` | Theo Q8 |
| KB-37 | Gửi tín hiệu tới server điều khiển đèn (`LightZoneIndex`) | Nếu bật + luật bật | Server + Client | `MainForm:993-1001` | Theo Q8 |
| KB-38 | Gửi email | Nếu `SendEmail` | Chỉ Server | `MainForm:1003-1010` | Giữ (outbox) |
| KB-39 | Chạy tour camera | Nếu `GoToTour > 0` | Chỉ Server | `MainForm:1011-1015` | Giữ |
| KB-40 | Gửi SMS | Nếu luật `SendSMS` **và** `IsSendSMS()` (cấu hình chung) | Chỉ Server | `MainForm:1019-1026` | Giữ (outbox, có thử lại) |
| KB-41 | Gửi Zalo | Nếu `SendZalo` | Chỉ Server | `MainForm:1027-1032` | Giữ |
| KB-42 | Bật output (còi/đèn) theo danh sách `OutputID` | Nếu `SetOutput`; **bỏ qua nếu bật "tự tắt còi" với thời gian = 0**; ghi `LastActiveTimeOutput`, đánh dấu `IsAutoTurnOnOutput` | Chỉ Server | `MainForm:1034-1072`, `1052` | Giữ; đổi: "tắt còi" là cấu hình rõ ràng, không dùng thời gian = 0 |
| KB-43 | `KeepOutputState` ("giữ output tới khi hết tín hiệu") | **Không làm gì** — khối lệnh rỗng | — | `MainForm:1060-1062` | [Cần hỏi] Q-D6 |
| KB-44 | Đầu vào không cho điều khiển bằng thẻ | Output vừa bật bị khoá đổi bằng thẻ (`IsPermitChangeStateByCard = false`) | Server | `MainForm:1063-1065` | Theo Q9 |

### F. Output / còi sau khi bật

| Mã | Cho trước | Khi | Thì (bản cũ) | Nguồn | Bản mới |
|---|---|---|---|---|---|
| KB-45 | Bật "tự tắt còi", output do báo động bật (`IsAutoTurnOnOutput`), đã quá `sirenActiveTime` giây | Mỗi giây (Server) | Tắt output **chỉ khi giờ hiện tại nằm trong khung tự tắt của ngày đó** (`SunStart/SunStop` … `SatStart/SatStop`) | `MainForm:3418-3420`, `4249-4400` | [Cần hỏi] Q-D7 |
| KB-46 | Người dùng chọn đầu ra trên cây | Bấm "Bật/tắt" (thiết bị đang kết nối) | Đảo trạng thái output, dừng âm thanh + nhấp nháy; cho phép đổi bằng thẻ lại | `MainForm:2194-2225` | Giữ (lệnh có commandId, kiểm quyền) |
| KB-47 | DISARM tay / thẻ DisableAlarm | — | Nhả output **qua lại luật**: gọi lại bộ chọn luật (KB-27) cho mọi đầu vào rồi tắt output của luật được chọn — luật đang trong thời gian rearm hoặc ngoài lịch **không** được nhả | `MainForm:3075-3086`, `1112-1160` | Đổi: DISARM nhả mọi output do báo động bật. Xem L-02 |

### G. Tạm dừng (bypass) đầu vào

| Mã | Cho trước | Khi | Thì (bản cũ) | Nguồn | Bản mới |
|---|---|---|---|---|---|
| KB-48 | Server | Chọn "Tạm dừng báo động" trên đầu vào | Đảo `IsReadyForAlarm`, lưu CSDL; đầu vào vẫn ghi sự kiện nhưng không hành động; bảng LED không bật | `MainForm:2263-2289`, `880`, `1166` | Giữ (bypass có người làm, có thời hạn tuỳ chọn — Đổi) |
| KB-49 | Client | Chọn "Tạm dừng báo động" | Gọi REST `/pausealarm` tới Server (Basic auth bằng mật khẩu người dùng) | `MainForm:2291-2310`, `RESTServer.cs:186-224` | Đổi: API có phiên đăng nhập |

### H. Hàng rào trên sơ đồ

| Mã | Cho trước | Khi | Thì (bản cũ) | Nguồn | Bản mới |
|---|---|---|---|---|---|
| KB-50 | Đầu vào có hàng rào, đang ARM, không tạm dừng | Đầu vào báo động (kể cả xung ngắn) | Giữ nhấp nháy đỏ `mapFlashingTime` giây dù đầu vào đã về bình thường | `MainForm:889`, `Device Properties/MapControl.Fence.cs` (CLAUDE.md bản cũ, gotcha 21) | Đổi (`Ke-hoach-ban-do.md` mục 6 B2, B3): chỉ nhấp nháy theo luật có tích nhấp nháy bản đồ (khi sửa bản đồ: hàng rào chưa có luật nào tích ⇒ "Cần xem lại"); giữ 60 s, chỉnh 5–3600 theo máy (MAP-06) |
| KB-51 | Như KB-50 | DISARM (mọi đường) | Xoá giữ nhấp nháy | `MainForm:3027`, `3111` | Đổi (B2): DISARM một site xoá giữ của luật **Khi ARM** thuộc site đó; luật **Luôn báo** (nút khẩn) giữ tới hết giờ (MAP-06) |
| KB-52 | Hàng rào | Thiết bị mất kết nối / tạm dừng / Deactive / bất thường | Màu: xám nét đứt / xám / đỏ (nhấp nháy khi ARM); báo động đang giữ ưu tiên hơn mất kết nối | `MapControl.Fence.cs` (`GetFenceState`) | Giữ (hiển thị WPF) |

### I. Sự kiện, xử lý sự kiện, máy Client

| Mã | Cho trước | Khi | Thì (bản cũ) | Nguồn | Bản mới |
|---|---|---|---|---|---|
| KB-53 | Server | Có sự kiện | Server ghi CSDL (`AddNewEvent`, khoá `MAX(ID)+1`), phát MQTT `cms/alarm/event/device` cho Client | `MainForm:720-735`, `764`, `Configuration.cs:3804-3838` | Đổi: identity, outbox; mất sự kiện khi ghi đồng thời là lỗi đã biết (CLAUDE.md bản cũ) |
| KB-54 | Client | Nhận sự kiện qua MQTT | Chạy **cùng** bộ xử lý: không ghi CSDL; nếu **ARM theo trạng thái của chính Client** → chạy `ProcessInput` (âm thanh, sơ đồ, MQTT ngoài, BDTT, đèn); đọc đường dẫn ảnh/video từ CSDL | `MainForm:5833-5841`, `741-748` | Đổi: trạng thái ARM, báo động do Server quyết, Client chỉ hiển thị. Xem L-04 |
| KB-55 | — | Sự kiện được ghi | Loại sự kiện lưu là **chuỗi đã dịch theo ngôn ngữ lúc ghi** ("Báo động" hoặc `IN_ALARM`) | `StaticPool.cs:75-105` | Đổi: mã; Migrator phải nhận cả hai dạng |
| KB-56 | — | Muốn ghi "cách xử lý / tình trạng" cho sự kiện | Form `frmEventSolution` **không được gọi ở đâu**; `IsProcessed` không bao giờ được đặt → mọi sự kiện "Chưa xử lý" | `frmEventSolution.cs`, `Configuration.cs:3892` | Đổi: vòng đời vụ báo động (nhận / xử lý / đóng có mã kết quả) |
| KB-57 | REST `/system/sensors` | Gọi API | Trạng thái "Alarm" khi `CurrentState == 1`, **không** xét `NormalState` → cảm biến thường đóng báo sai | `RESTServer.cs:365-400` | Theo Q8; sửa nếu giữ |

### J. Biến thể và thiết bị đặc thù

| Mã | Cho trước | Khi | Thì (bản cũ) | Nguồn | Bản mới |
|---|---|---|---|---|---|
| KB-58 | `oemInfo == "ICT"` | Đầu vào đổi trạng thái | Chỉ ghi sự kiện nếu đầu vào có luật qua được kiểm rearm + lịch; lần kiểm này **đã cập nhật thời điểm rearm** → `ProcessInput` ngay sau đó bỏ qua luật → **không hành động** khi `RearmInterval > 0` | `MainForm:718-726`, `741-743`, `1222-1251` | [Cần hỏi] Q10 (còn khách ICT?). Xem L-08 |
| KB-59 | Đầu vào là cảm biến hồng ngoại không dây EBS | Báo động | Tự đưa về bình thường sau 1 giây (cảm biến xung) | `MainForm:1080-1083`, `4653-4666` | Giữ ý: loại vùng "xung" (giữ báo động) |
| KB-60 | Có bảng LED | Đầu vào (không tạm dừng) đổi | Bật/tắt đèn LED `LedIndex` theo bất thường / bình thường — **kể cả khi DISARM** | `MainForm:705-708`, `1162-1209` | Theo Q9 |
| KB-61 | Bật "tự khởi động lại" | Đúng giờ `autoRestartAt` | Khởi động lại app | `MainForm:3399-3407` | Bỏ (Windows Service tự phục hồi) |

## 3. Lỗi / điểm yếu của bản cũ (không mang sang bản mới)

| Mã | Mức (nếu là bản cũ) | Vấn đề | Bằng chứng | Khả năng |
|---|---|---|---|---|
| L-01 | P1 | DISARM bằng lịch / REST / AlarmService **không** nhả output, **không** dừng âm thanh (chỉ DISARM tay, SMS, thẻ mới nhả) | KB-15, KB-25 | Thường (khi dùng lịch ARM) |
| L-02 | P1 | Nhả output khi DISARM đi qua bộ chọn luật → output của luật đang trong rearm (mặc định 5 s) hoặc ngoài lịch **không được nhả**; đồng thời cập nhật thời điểm rearm từ luồng nền (không khoá) | KB-47, `MainForm:3020`, `1222-1251` | Thỉnh thoảng (DISARM ngay sau báo động) — **chưa kiểm trên thiết bị** |
| L-03 | P1 | ARM/DISARM bằng SMS và thẻ **sửa cấu hình** (`Deactive` của mọi kênh / luật) và lưu CSDL; DISARM bằng SMS rồi ARM tay → mọi kênh vẫn `Deactive` → **không còn sự kiện, không báo động** | KB-17, KB-18, KB-21–23, KB-11 | Thỉnh thoảng (khách dùng SMS) |
| L-04 | P2 | Client tự giữ trạng thái ARM riêng (không đồng bộ từ Server) mà vẫn chạy âm thanh / sơ đồ / MQTT ngoài / BDTT / đèn → Client và Server lệch nhau; nhiều Client có thể gửi trùng ra hệ thống ngoài | KB-54 | Thường (hệ có Client) |
| L-05 | P2 | REST ARM khi lịch ARM đang bật → giây sau lịch đặt lại trạng thái (ARM qua REST "không ăn" ngoài khung giờ); REST so mật khẩu dạng chữ thường | KB-14, KB-25, `RESTServer.cs:296`, `350` | Thỉnh thoảng |
| L-06 | P2 | Luật có lịch rỗng / bắt đầu = kết thúc không bao giờ kích hoạt; form sửa luật biến lịch rỗng thành "00:00:00;00:00:00" | KB-29, KB-30 | Thỉnh thoảng — người dùng không thấy lỗi |
| L-07 | P2 | Thời lượng âm thanh tính sai đơn vị (gấp 10 lần thời gian nhấp nháy) | KB-33 | Thường — **chưa kiểm trên máy thật** |
| L-08 | P2 | OEM ICT: kiểm luật để quyết định ghi sự kiện làm mất lượt rearm → không hành động | KB-58 | Thường với khách ICT |
| L-09 | P2 | Kiểm số điện thoại SMS bằng `Contains(Substring(3))` trên chuỗi danh sách → chuỗi con khớp được (số lạ trùng một phần) | `MainForm:2370` | Hiếm |
| L-10 | P2 | **Nghi lỗi:** worker kết nối lại chạy cả trên Client (không kiểm `isServer`); `Line.IsConnected()` ở Client lấy trạng thái từ Server → Server mất kết nối thì Client tự `Start()` Line = **Client mở kết nối thẳng tới thiết bị** (trùng phiên với Server) | `MainForm:4183-4225`, `Objects/Line.cs:283-300` | **Cần kiểm trên hệ có Client** |
| L-11 | P3 | Thiết bị mất kết nối không thành sự kiện cần xử lý | KB-10 | Thường |
| L-12 | P3 | Cờ `GotoMap`, `KeepOutputState` của luật không có tác dụng; form xử lý sự kiện không dùng | KB-31, KB-43, KB-56 | — |
| L-13 | P2 (bảo mật) | Repo cũ có **access token Zalo viết cứng**: `He thong/CMS_MainForm.cs:5986` (trong chú thích) và `StaticPool.cs:476` (trong code) — không chép giá trị vào đây | đọc khi rà | Cần thu hồi / xoá khỏi repo cũ (ngoài phạm vi phiếu này) |

## 4. Câu hỏi cần chủ dự án trả lời

| Mã | Câu hỏi | Ảnh hưởng |
|---|---|---|
| Q-D1 | ARM/DISARM tay có nên **tắt lịch ARM tới khi khởi động lại** như bản cũ, hay lịch tự chạy lại ở mốc giờ kế tiếp? | Lịch khu vực (G1-A5) |
| Q-D2 | Khách dùng ARM/DISARM bằng SMS có hiểu là "bật/tắt cả kênh" (Deactive) không, hay chỉ cần ARM/DISARM? | KB-17, KB-18 |
| Q-D3 | Lịch luật với bắt đầu = kết thúc (vd 00:00–00:00): "cả ngày" hay "không bao giờ"? | KB-29, Migrator |
| ~~Q-D4~~ | ~~Có cần tuỳ chọn "không nhảy sơ đồ" cho từng luật (bản cũ có cờ nhưng không dùng)?~~ **Đã chốt** theo `Ke-hoach-ban-do.md` 3.5 (duyệt 2026-11-25): có — tích "Nhấp nháy và nhảy tới bản đồ" của từng luật | KB-31 |
| Q-D5 | Thời lượng âm thanh báo động mong muốn: bằng thời gian nhấp nháy, tới khi trực ban nhận, hay cấu hình riêng? | KB-33 |
| Q-D6 | "Giữ output tới khi hết tín hiệu đầu vào" có cần không (bản cũ chưa làm)? | KB-43 |
| Q-D7 | Tự tắt còi theo khung giờ từng ngày trong tuần: khách có dùng? Ngoài khung thì còi kêu tới khi DISARM là đúng ý? | KB-45 |
| Q8–Q10 | (đã có trong `Review-ke-hoach-cms-alarm-next.md`) đối tác dùng REST / BDTT / MQTT ngoài / đèn; thẻ, LED, SMS; OEM ICT | KB-21–25, 34, 36, 37, 57–60 |

## 5. Ảnh hưởng tới các phiếu khác

1. **Lệch hợp đồng G1-00 (cần phiếu "Hợp đồng" sửa trước G1-B2):** bản cũ chỉ làm **lần đọc nền một lần mỗi lần chạy Server**; sau khi
   kết nối lại, thay đổi trong lúc mất kết nối **phải báo động** (KB-08). ADR 0007 và chú thích `PointChange.OldValue` hiện ghi
   "lần đọc nền sau mỗi lần kết nối / kết nối lại" → nếu làm đúng như vậy, đột nhập trong lúc mất kết nối sẽ bị nuốt.
   Đề xuất: lần đọc nền chỉ ở lần kết nối **đầu tiên** của kết nối đó trong một lần chạy (hoặc sau khi cấu hình kết nối đổi);
   kết nối lại → so với trạng thái đã biết, phát `PointChange` bình thường. Sửa ADR 0007 + chú thích trong `DeviceGatewayEvent.cs`.
2. **G1-A3 (rule engine):** chuyển KB-01–07, KB-11–15, KB-27–29, KB-42, KB-45–48, KB-50–51 thành test bảng kịch bản; các mục **Đổi**
   viết test theo hành vi mới, ghi mã KB tương ứng trong tên test để truy vết.
3. **G1-A5 (ARM/DISARM):** mọi đường DISARM (tay, lịch, SMS, thẻ, REST) dùng **một** xử lý: nhả output do báo động bật, dừng âm thanh,
   xoá giữ hàng rào (sửa L-01, L-02). ARM không sửa cấu hình kênh (L-03).
4. **Migrator (GĐ2):** loại sự kiện là chuỗi dịch (KB-55); lịch luật "00:00:00;00:00:00" (KB-30) cần quy đổi theo Q-D3; `Deactive`
   hàng loạt do SMS/thẻ (L-03) — cảnh báo khi nhập.
